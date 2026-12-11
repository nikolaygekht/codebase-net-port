/* ==========================================================================
 * case-relpos.cpp — PPARENT, PCHILD + .cdx, PGRAND + .cdx, PSIB + .cdx, PTHIRD,
 *                   and RELPOS.relate.dump.txt
 *
 * Positioning a child from its parent's current record (specs/RELATIONS.md
 * section 3 and 4.4): relate4doOne and relate4doAll, by tag and by record
 * number, the three relation types and the three actions on a miss. And the
 * key the reference builds from the parent expression, from expr4key, which is
 * public; the null-marker reconcile and the cut to the match length happen in a
 * static function after it, so the key is recorded before them. Step 016,
 * claude/dev/016-child-positioning; its PLAN.md lists every relation (r1-r23),
 * tree (t1-t4) and parent record (p1-p7) with what each is there to catch.
 *
 * Every call is made from a known state: the parent on the record named, every
 * other table of the relation on its record 1 with no tag selected, PTHIRD
 * where the row says. So a miss that does not move a child shows as record 1,
 * and the tag a lookup selects shows by name.
 *
 * Added 2026-12-10, step 016 sub-step 1. The data below belongs to this case
 * alone — see cases.h.
 * ========================================================================== */

#include "d4all.h"

#include <stdio.h>
#include <string.h>

#include "util.h"
#include "dump-index.h"
#include "cases.h"

/* --------------------------------------------------------------- test data */

#define PARENT_ROWS 7
#define CHILD_ROWS  8
#define CHILD_DELETED 7      /* record number of the deleted child record */
#define CHILD_BLANK   6      /* record number of the child record with every key blank */

typedef struct
{
   const char *text;     /* P_TEXT; P_SHORT is its first three bytes, P_LONG it padded to 8 plus "zzzz" */
   const char *ntext;    /* P_NTEXT; 0 is null */
   const char *gen;      /* P_GEN */
   const char *num;      /* P_NUM, as text; "" leaves it blank */
   const char *date;     /* P_DATE, CCYYMMDD; "" leaves it blank */
   const char *recno;    /* P_RECNO, as text */
   int         integer;  /* P_INT */
} PARENTROW;

static const PARENTROW PARENTS[PARENT_ROWS] =
{
   /*   text      ntext     gen       num     date        recno   int */
   { "beta",   "beta",   "BETA",   "2.00", "20000102", "2.00",   2 },   /* p1 hits; duplicates */
   { "carrot", "carrot", "CARROT", "2.50", "20000110", "2.70",   9 },   /* p2 misses between keys; truncation */
   { "\xFEzulu", "\xFEzulu", "ZULU", "99.00","20991231", "9.00", 100 },   /* p3 past the last key (0xFE is above école's 0xE9); count + 1 */
   { "",       "",       "",       "",     "",         "0.00",   0 },   /* p4 blank parents */
   { "betty",  "betty",  "BETTY",  "1.00", "20000101", "-1.00",  1 },   /* p5 the shortened match length */
   { "gamma",  0,        "GAMMA",  "7.00", "20000107", "8.00",   7 },   /* p6 the deleted child; a null parent */
   { "delta",  "delta",  "ECOLE",  "4.00", "20000105", "5.00",   5 },   /* p7 the collated hit */
};

typedef struct
{
   const char *text;     /* CH_TEXT, and CH_NTEXT (null where this is the blank record) */
   const char *num;
   const char *date;
   int         integer;
   const char *link;
} CHILDROW;

static const CHILDROW CHILDREN[CHILD_ROWS] =
{
   { "alpha",   "1.00", "20000101", 1, "g1" },
   { "beta",    "2.00", "20000102", 2, "g2" },
   { "beta",    "2.00", "20000102", 2, "g2" },
   { "betamax", "3.00", "20000103", 3, "g3" },
   { "delta",   "4.00", "20000105", 4, "g4" },
   { "",        "",     "",         0, ""   },   /* every key blank, CH_NTEXT null */
   { "gamma",   "7.00", "20000107", 7, "g7" },   /* deleted */
   { "\xE9" "cole", "8.00", "20000108", 8, "g8" },   /* école, cp1252, against ECOLE under GENERAL */
};

static const char *GRANDS[]   = { "g1", "g2", "", "g4" };   /* "" is the blank key the cascade could match */
static const char *SIBLINGS[] = { "g1", "g2", "g3", "g4" };
static const char *THIRDS[]   = { "alpha", "delta", "beta" };

typedef struct
{
   const char *id;
   const char *expr;
   const char *tag;      /* 0: by record number */
   int         type;
   int         action;
   int         matchLen; /* 0: leave the default */
} RELROW;

static const RELROW RELATIONS[] =
{
   { "r1",  "P_TEXT",  "C_TEXT",  relate4exact,  relate4blank,     0 },
   { "r2",  "P_TEXT",  "C_TEXT",  relate4approx, relate4blank,     0 },
   { "r3",  "P_TEXT",  "C_TEXT",  relate4exact,  relate4skipRec,   0 },
   { "r4",  "P_TEXT",  "C_TEXT",  relate4exact,  relate4terminate, 0 },
   { "r5",  "P_SHORT", "C_TEXT",  relate4exact,  relate4blank,     0 },
   { "r6",  "P_LONG",  "C_TEXT",  relate4exact,  relate4blank,     0 },
   { "r7",  "P_TEXT",  "C_TEXT",  relate4exact,  relate4blank,     3 },
   { "r8",  "P_NTEXT", "C_NTEXT", relate4exact,  relate4blank,     0 },
   { "r9",  "P_NTEXT", "C_TEXT",  relate4exact,  relate4blank,     0 },
   { "r10", "P_TEXT",  "C_NTEXT", relate4exact,  relate4blank,     0 },
   { "r11", "P_NUM",   "C_NUM",   relate4exact,  relate4blank,     0 },
   { "r12", "P_DATE",  "C_DATE",  relate4exact,  relate4blank,     0 },
   { "r13", "P_GEN",   "C_GEN",   relate4exact,  relate4blank,     0 },
   { "r14e","P_TEXT",  "C_DESC",  relate4exact,  relate4blank,     0 },
   { "r14a","P_TEXT",  "C_DESC",  relate4approx, relate4blank,     0 },
   { "r15", "P_TEXT",  "C_DEXP",  relate4exact,  relate4blank,     0 },
   { "r16", "P_RECNO", 0,         relate4exact,  relate4blank,     0 },
   { "r17", "P_RECNO", 0,         relate4approx, relate4blank,     0 },
   { "r18", "P_INT",   0,         relate4exact,  relate4blank,     0 },
   { "r19", "P_TEXT",  0,         relate4exact,  relate4blank,     0 },
   { "r20", "PTHIRD->T_TEXT", "C_TEXT", relate4exact, relate4blank, 0 },
   { "r21", "P_TEXT",  "C_TEXT",  relate4scan,   relate4blank,     0 },
   { "r22", "P_TEXT",  "C_INT",   relate4exact,  relate4blank,     0 },
   { "r23", "P_INT",   "C_INT",   relate4exact,  relate4blank,     0 },
   /* Added at the step's close: wide keys, and a short parent through DESCEND. */
   { "r24", "P_W",     "C_WMACH", relate4exact,  relate4blank,     0 },
   { "r25", "P_W",     "C_WGEN",  relate4exact,  relate4blank,     0 },
   { "r26", "P_O",     "C_O",     relate4exact,  relate4blank,     0 },
   { "r27", "P_SHORT", "C_DEXP",  relate4exact,  relate4blank,     0 },
};

/* A text value as the wide string CodeBase stores: each byte its own code unit,
 * which is the cp1252 character for every byte this case uses (é is U+00E9). */
static void assignWide( FIELD4 *field, const char *text )
{
   WSTR5 wide[32];
   int i;

   for ( i = 0; text[i] != 0 && i < 31; i++ )
      wide[i] = (WSTR5)(unsigned char)text[i];
   wide[i] = 0;
   if ( i > 0 )
      f4assignWideString( field, wide );
}

/* ------------------------------------------------------------ the tables */

static int addRows( CODE4 *cb, DATA4 *data, const char **texts, int count )
{
   int i;
   for ( i = 0; i < count; i++ )
   {
      if ( d4appendStart( data, 0 ) < 0 )  return fail( cb, "d4appendStart" );
      d4blank( data );
      f4assign( d4fieldJ( data, 1 ), texts[i] );
      if ( d4append( data ) < 0 )          return fail( cb, "d4append" );
   }
   return 0;
}

static int createParent( CODE4 *cb, const char *outDir )
{
   static FIELD4INFO fields[] =
   {
      { (char *)"P_TEXT",  'C',  8, 0, 0 },
      { (char *)"P_SHORT", 'C',  3, 0, 0 },
      { (char *)"P_LONG",  'C', 12, 0, 0 },
      { (char *)"P_NTEXT", 'C',  8, 0, r4null },
      { (char *)"P_GEN",   'C',  8, 0, 0 },
      { (char *)"P_NUM",   'N',  6, 2, 0 },
      { (char *)"P_RECNO", 'N',  8, 2, 0 },
      { (char *)"P_INT",   'I',  4, 0, 0 },
      { (char *)"P_DATE",  'D',  8, 0, 0 },
      { (char *)"P_W",     'W', 16, 0, 0 },   /* eight code units */
      { (char *)"P_O",     'O', 16, 0, 0 },
      { 0, 0, 0, 0, 0 }
   };

   char path[520], longText[16];
   DATA4 *data;
   int i;

   sprintf( path, "%s\\PPARENT.DBF", outDir );
   data = d4create( cb, path, fields, 0 );
   if ( data == 0 )
      return fail( cb, "d4create PPARENT.DBF" );

   for ( i = 0; i < PARENT_ROWS; i++ )
   {
      const PARENTROW *p = &PARENTS[i];

      if ( d4appendStart( data, 0 ) < 0 )  { d4close( data ); return fail( cb, "d4appendStart" ); }
      d4blank( data );

      f4assign( d4fieldJ( data, 1 ), p->text );
      f4assignN( d4fieldJ( data, 2 ), p->text, (unsigned)( strlen( p->text ) < 3 ? strlen( p->text ) : 3 ) );
      sprintf( longText, "%-8szzzz", p->text );
      f4assign( d4fieldJ( data, 3 ), p->text[0] ? longText : "" );
      if ( p->ntext == 0 )
         f4assignNull( d4fieldJ( data, 4 ) );
      else
         f4assign( d4fieldJ( data, 4 ), p->ntext );
      f4assign( d4fieldJ( data, 5 ), p->gen );
      if ( p->num[0] )
         f4assign( d4fieldJ( data, 6 ), p->num );
      f4assign( d4fieldJ( data, 7 ), p->recno );
      f4assignInt( d4fieldJ( data, 8 ), p->integer );
      if ( p->date[0] )
         f4assign( d4fieldJ( data, 9 ), p->date );
      assignWide( d4fieldJ( data, 10 ), p->text );
      assignWide( d4fieldJ( data, 11 ), p->text );

      if ( d4append( data ) < 0 )          { d4close( data ); return fail( cb, "d4append" ); }
   }

   return finish( cb, data, outDir, "PPARENT.DBF" );
}

static int createChild( CODE4 *cb, const char *outDir )
{
   static FIELD4INFO fields[] =
   {
      { (char *)"CH_TEXT",  'C', 8, 0, 0 },
      { (char *)"CH_NTEXT", 'C', 8, 0, r4null },
      { (char *)"CH_NUM",   'N', 6, 2, 0 },
      { (char *)"CH_DATE",  'D', 8, 0, 0 },
      { (char *)"CH_INT",   'I', 4, 0, 0 },
      { (char *)"CH_GEN",   'C', 8, 0, 0 },
      { (char *)"CH_LINK",  'C', 8, 0, 0 },
      { (char *)"CH_ID",    'I', 4, 0, 0 },   /* tells the two "beta" records apart for the scan gates */
      { (char *)"CH_W",     'W', 16, 0, 0 },
      { (char *)"CH_O",     'O', 16, 0, 0 },
      { 0, 0, 0, 0, 0 }
   };

   /* name         expression                filter  unique  descending */
   static TAG4INFO machineTags[] =
   {
      { (char *)"C_TEXT",  (char *)"CH_TEXT",           0, 0, 0 },
      { (char *)"C_NTEXT", (char *)"CH_NTEXT",          0, 0, 0 },
      { (char *)"C_NUM",   (char *)"CH_NUM",            0, 0, 0 },
      { (char *)"C_DATE",  (char *)"CH_DATE",           0, 0, 0 },
      { (char *)"C_INT",   (char *)"CH_INT",            0, 0, 0 },
      { (char *)"C_DESC",  (char *)"CH_TEXT",           0, 0, r4descending },
      { (char *)"C_DEXP",  (char *)"DESCEND(CH_TEXT)",  0, 0, 0 },
      { (char *)"C_WMACH", (char *)"CH_W",              0, 0, 0 },
      { (char *)"C_O",     (char *)"CH_O",              0, 0, 0 },
      { 0, 0, 0, 0, 0 }
   };

   static TAG4INFO generalTag[] =
   {
      { (char *)"C_GEN", (char *)"CH_GEN", 0, 0, 0 },
      { 0, 0, 0, 0, 0 }
   };

   static TAG4INFO wideGeneralTag[] =
   {
      { (char *)"C_WGEN", (char *)"CH_W", 0, 0, 0 },
      { 0, 0, 0, 0, 0 }
   };

   char path[520];
   DATA4 *data;
   INDEX4 *index;
   int i, rc;

   sprintf( path, "%s\\PCHILD.DBF", outDir );

   /* cp1252 selects GENERAL's cp1252 array when C_GEN is created (case-cdxcoll.cpp). */
   c4setCodePage( cb, cp1252 );
   data = d4create( cb, path, fields, 0 );
   c4setCodePage( cb, cp0 );
   if ( data == 0 )
      return fail( cb, "d4create PCHILD.DBF" );

   for ( i = 0; i < CHILD_ROWS; i++ )
   {
      const CHILDROW *c = &CHILDREN[i];

      if ( d4appendStart( data, 0 ) < 0 )  { d4close( data ); return fail( cb, "d4appendStart" ); }
      d4blank( data );

      f4assign( d4fieldJ( data, 1 ), c->text );
      if ( i + 1 == CHILD_BLANK )
         f4assignNull( d4fieldJ( data, 2 ) );
      else
         f4assign( d4fieldJ( data, 2 ), c->text );
      if ( c->num[0] )
         f4assign( d4fieldJ( data, 3 ), c->num );
      if ( c->date[0] )
         f4assign( d4fieldJ( data, 4 ), c->date );
      f4assignInt( d4fieldJ( data, 5 ), c->integer );
      f4assign( d4fieldJ( data, 6 ), c->text );
      f4assign( d4fieldJ( data, 7 ), c->link );
      f4assignInt( d4fieldJ( data, 8 ), i + 1 );
      assignWide( d4fieldJ( data, 9 ), c->text );
      assignWide( d4fieldJ( data, 10 ), c->text );

      if ( d4append( data ) < 0 )          { d4close( data ); return fail( cb, "d4append" ); }
   }

   if ( d4go( data, CHILD_DELETED ) != 0 )  { d4close( data ); return fail( cb, "d4go deleted" ); }
   d4delete( data );

   index = i4create( data, 0, machineTags );
   if ( index == 0 )
   {
      d4close( data );
      return fail( cb, "i4create PCHILD.cdx" );
   }

   c4setCollatingSequence( cb, sort4general );
   rc = i4tagAdd( index, generalTag );
   c4setCollatingSequence( cb, sort4machine );
   if ( rc < 0 )
   {
      d4close( data );
      return fail( cb, "i4tagAdd C_GEN" );
   }

   /* A wide tag under GENERAL: i4tagAdd reads the character collateName for it
    * (i4add.c:746-750), as case-wgen.cpp explains. */
   cb->collateName = collate4generalCp1252;
   rc = i4tagAdd( index, wideGeneralTag );
   cb->collateName = collate4none;
   if ( rc < 0 )
   {
      d4close( data );
      return fail( cb, "i4tagAdd C_WGEN" );
   }

   rc = finish( cb, data, outDir, "PCHILD.DBF" );
   if ( rc == 0 )
      rc = dumpIndex( cb, outDir, "PCHILD.DBF", "PCHILD.cdx" );
   return rc;
}

static int createOneField( CODE4 *cb, const char *outDir, const char *name, const char *field,
                           const char *tagName, const char **texts, int count )
{
   FIELD4INFO fields[2];
   TAG4INFO tags[2];
   char path[520], file[64], cdx[64];
   DATA4 *data;
   INDEX4 *index;
   int rc;

   memset( fields, 0, sizeof( fields ) );
   fields[0].name = (char *)field;
   fields[0].type = 'C';
   fields[0].len = 8;

   sprintf( file, "%s.DBF", name );
   sprintf( path, "%s\\%s", outDir, file );
   data = d4create( cb, path, fields, 0 );
   if ( data == 0 )
      return fail( cb, "d4create one-field table" );

   if ( addRows( cb, data, texts, count ) != 0 )
   {
      d4close( data );
      return 1;
   }

   if ( tagName != 0 )
   {
      memset( tags, 0, sizeof( tags ) );
      tags[0].name = (char *)tagName;
      tags[0].expression = (char *)field;
      index = i4create( data, 0, tags );
      if ( index == 0 )
      {
         d4close( data );
         return fail( cb, "i4create one-field table" );
      }
   }

   rc = finish( cb, data, outDir, file );
   if ( rc == 0 && tagName != 0 )
   {
      sprintf( cdx, "%s.cdx", name );
      rc = dumpIndex( cb, outDir, file, cdx );
   }
   return rc;
}

/* -------------------------------------------------------------- the dump */

typedef struct
{
   DATA4 *parent;
   DATA4 *child;
   DATA4 *grand;
   DATA4 *sib;
   DATA4 *third;
} HANDLES;

static int takeError( CODE4 *cb )
{
   int code = (int)error4code( cb );
   error4set( cb, 0 );
   return code;
}

/* A table's state as the dump records it. */
static void writeState( FILE *fp, const char *label, DATA4 *data )
{
   TAG4 *tag = d4tagSelected( data );
   fprintf( fp, " %s=%ld,eof=%d,bof=%d,tag=%s", label, (long)d4recNo( data ),
            d4eof( data ) ? 1 : 0, d4bof( data ) ? 1 : 0, tag ? t4alias( tag ) : "none" );
}

/* Every table but the parent back on its record 1 with no tag selected. */
static void resetOthers( CODE4 *cb, HANDLES *h )
{
   DATA4 *others[] = { h->child, h->grand, h->sib };
   int i;
   for ( i = 0; i < 3; i++ )
   {
      d4tagSelect( others[i], 0 );
      d4go( others[i], 1 );
   }
   takeError( cb );
}

static void writeExpr( FILE *fp, const char *expr )
{
   fprintf( fp, " expr=" );
   dumpEscapedBytes( fp, expr, (unsigned long)strlen( expr ) );
}

static void writeKey( FILE *fp, CODE4 *cb, const char *id, RELATE4 *node, DATA4 *parent )
{
   char *ptr;
   int len;

   expr4context( node->masterExpr, parent );
   len = expr4key( node->masterExpr, &ptr, node->dataTag->tagFile );

   fprintf( fp, "%s", id );
   if ( len < 0 )
   {
      fprintf( fp, " result=refused errorCode=%d\n", takeError( cb ) );
      return;
   }
   fprintf( fp, " len=%d key=", len );
   dumpEscapedBytes( fp, ptr, (unsigned long)len );
   fprintf( fp, "\n" );
}

static void writeDoOne( FILE *fp, CODE4 *cb, const char *id, RELATE4 *node, HANDLES *h )
{
   int rc = relate4doOne( node );
   int code = takeError( cb );

   fprintf( fp, "%s rc=%d errorCode=%d", id, rc, code );
   writeState( fp, "child", node->data );
   fprintf( fp, "\n" );
}

static int relationRows( FILE *fp, CODE4 *cb, HANDLES *h )
{
   int r, p;
   char id[64];

   for ( r = 0; r < (int)( sizeof( RELATIONS ) / sizeof( RELATIONS[0] ) ); r++ )
   {
      const RELROW *row = &RELATIONS[r];
      RELATE4 *root, *node;
      TAG4 *tag = row->tag ? d4tag( h->child, row->tag ) : 0;

      root = relate4init( h->parent );
      if ( root == 0 )
         return fail( cb, "relate4init PPARENT" );

      fprintf( fp, "%s", row->id );
      writeExpr( fp, row->expr );
      fprintf( fp, " tag=%s type=%d action=%d", row->tag ? row->tag : "none", row->type, row->action );

      node = relate4createSlave( root, h->child, row->expr, tag );
      if ( node == 0 )
      {
         fprintf( fp, " create=refused errorCode=%d\n", takeError( cb ) );
         relate4free( root, 0 );
         takeError( cb );
         continue;
      }
      relate4type( node, row->type );
      relate4errorAction( node, row->action );
      if ( row->matchLen > 0 )
         relate4matchLen( node, row->matchLen );
      fprintf( fp, " create=ok matchLen=%d errorCode=%d\n", node->matchLen, takeError( cb ) );

      for ( p = 0; p < PARENT_ROWS; p++ )
      {
         int passes = strcmp( row->id, "r20" ) == 0 ? 2 : 1;
         int pass;

         for ( pass = 0; pass < passes; pass++ )
         {
            if ( passes == 2 )
            {
               if ( pass == 0 ) d4go( h->third, 2 ); else d4goEof( h->third );
               sprintf( id, "%s.p%d.%s", row->id, p + 1, pass == 0 ? "third2" : "thirdEof" );
            }
            else
               sprintf( id, "%s.p%d", row->id, p + 1 );

            d4go( h->parent, p + 1 );
            resetOthers( cb, h );

            if ( tag != 0 )
            {
               fprintf( fp, "[key] " );
               writeKey( fp, cb, id, node, h->parent );
            }

            fprintf( fp, "[doone] " );
            writeDoOne( fp, cb, id, node, h );
         }
      }

      relate4free( root, 0 );
      takeError( cb );
   }
   return 0;
}

static int treeRows( FILE *fp, CODE4 *cb, HANDLES *h )
{
   int t, p;
   char id[64];

   for ( t = 1; t <= 4; t++ )
   {
      RELATE4 *root, *child, *grand = 0, *sib = 0;

      root = relate4init( h->parent );
      if ( root == 0 )
         return fail( cb, "relate4init PPARENT" );

      child = relate4createSlave( root, h->child, "P_TEXT", d4tag( h->child, "C_TEXT" ) );
      if ( child == 0 )
         return fail( cb, "createSlave tree child" );

      if ( t == 2 )
      {
         sib = relate4createSlave( root, h->sib, "PCHILD->CH_LINK", d4tag( h->sib, "S_TEXT" ) );
         if ( sib == 0 )
            return fail( cb, "createSlave tree sibling" );
      }
      else
      {
         grand = relate4createSlave( child, h->grand, "CH_LINK", d4tag( h->grand, "G_TEXT" ) );
         if ( grand == 0 )
            return fail( cb, "createSlave tree grandchild" );
      }

      if ( t == 3 )
         relate4errorAction( child, relate4skipRec );
      if ( t == 4 )
         relate4errorAction( grand, relate4terminate );
      takeError( cb );

      for ( p = 0; p < PARENT_ROWS; p++ )
      {
         int rc, code;

         d4go( h->parent, p + 1 );
         resetOthers( cb, h );

         rc = relate4doAll( root );
         code = takeError( cb );

         sprintf( id, "t%d.p%d", t, p + 1 );
         fprintf( fp, "[doall] %s rc=%d errorCode=%d", id, rc, code );
         writeState( fp, "child", h->child );
         if ( sib != 0 )
            writeState( fp, "sib", h->sib );
         else
            writeState( fp, "grand", h->grand );
         fprintf( fp, "\n" );
      }

      relate4free( root, 0 );
      takeError( cb );
   }
   return 0;
}

static int dumpPositions( CODE4 *cb, const char *outDir )
{
   char path[520];
   HANDLES h;
   FILE *fp;
   int rc;

   memset( &h, 0, sizeof( h ) );
   sprintf( path, "%s\\PPARENT.DBF", outDir );  h.parent = d4open( cb, path );
   sprintf( path, "%s\\PCHILD.DBF", outDir );   h.child  = d4open( cb, path );
   sprintf( path, "%s\\PGRAND.DBF", outDir );   h.grand  = d4open( cb, path );
   sprintf( path, "%s\\PSIB.DBF", outDir );     h.sib    = d4open( cb, path );
   sprintf( path, "%s\\PTHIRD.DBF", outDir );   h.third  = d4open( cb, path );
   if ( !h.parent || !h.child || !h.grand || !h.sib || !h.third )
   {
      code4close( cb );
      return fail( cb, "d4open RELPOS tables" );
   }

   sprintf( path, "%s\\RELPOS.relate.dump.txt", outDir );
   fp = fopen( path, "wb" );
   if ( fp == 0 )
   {
      code4close( cb );
      return fail( cb, "fopen RELPOS.relate.dump.txt" );
   }

   fprintf( fp, "# CodeBase.NET corpus child-positioning dump\n" );
   fprintf( fp, "# Generated by test-files-generator from the original CodeBase C library.\n" );
   fprintf( fp, "# Do not edit by hand; regenerate instead.\n" );
   fprintf( fp, "# Each line is prefixed by its section: [key], [doone] or [doall]. Every call starts from\n" );
   fprintf( fp, "# the parent on record p and every other table on record 1 with no tag selected.\n" );

   rc = relationRows( fp, cb, &h );
   if ( rc == 0 )
      rc = treeRows( fp, cb, &h );

   fclose( fp );
   code4close( cb );
   return rc;
}

/* ------------------------------------------------------------------- case */

int caseRelPos( CODE4 *cb, const char *outDir )
{
   int rc;

   printf( "PPARENT/PCHILD/PGRAND/PSIB/PTHIRD.DBF (0x30 + CDX, positioning children) ... " );

   cb->compatibility = 30;

   rc = createParent( cb, outDir );
   if ( rc == 0 ) rc = createChild( cb, outDir );
   if ( rc == 0 ) rc = createOneField( cb, outDir, "PGRAND", "GR_TEXT", "G_TEXT", GRANDS, 4 );
   if ( rc == 0 ) rc = createOneField( cb, outDir, "PSIB",   "SB_TEXT", "S_TEXT", SIBLINGS, 4 );
   if ( rc == 0 ) rc = createOneField( cb, outDir, "PTHIRD", "T_TEXT",  0,        THIRDS, 3 );
   if ( rc == 0 ) rc = dumpPositions( cb, outDir );

   if ( rc == 0 )
      printf( "5 tables, RELPOS.relate.dump.txt\n" );
   return rc;
}
