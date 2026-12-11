/* ==========================================================================
 * case-reltree.cpp — RTPARENT.DBF, RTCHILD.DBF + .cdx, RTGRAND.DBF + .cdx,
 *                    and RELTREE.relate.dump.txt
 *
 * The relation tree and its settings, before anything is positioned: what
 * relate4createSlave accepts and refuses, the match length relate4matchLen
 * computes and clamps (specs/RELATIONS.md §2.2-§2.4), the defaults and the
 * old values the setters return, how an expression names a field of another
 * open table (§7.2), and the two refusals of another table: in a tag (-510)
 * and in a relation's query (-710). Step 015, claude/dev/015-relation-tree.
 *
 *   - RTPARENT holds the fields parent expressions are written over, one per
 *     length and type pairing the rows below need.
 *   - RTCHILD holds the child tags: character, nullable, candidate over a
 *     nullable field, computed, shorter than the expression, GENERAL-collated
 *     (twice the length), numeric, integer and date.
 *   - RTGRAND is one level further down, for the duplicate refusals.
 *
 * Nothing here moves a cursor, so each table holds a handful of records.
 * Later RELATE steps write cases of their own rather than extend this one:
 * these files are frozen.
 *
 * Two mechanics worth knowing:
 *   - relate4matchLen returns at once while an error is pending
 *     (r4relate.c:2998-2999), so the error code is reset after every refusal.
 *   - A file is opened once per CODE4 unless singleOpen is OPEN4DENY_NONE
 *     (C4CODE.C:1045, D4OPEN.C:1526). The second RTCHILD handle -- a
 *     self-join's other side, and the ambiguous alias -- is opened with it set
 *     and closed again at once.
 *
 * The scratch table for the tag refusals is written into a subdirectory that
 * copy-corpus.bat does not copy, and deleted.
 *
 * Added 2026-12-10, step 015 sub-step 1. The data below belongs to this case
 * alone — see cases.h.
 * ========================================================================== */

#include "d4all.h"

#include <stdio.h>
#include <string.h>
#include <direct.h>

#include "util.h"
#include "dump-index.h"
#include "cases.h"

/* --------------------------------------------------------------- test data */

#define PARENT_ROWS 3
#define CHILD_ROWS  4
#define GRAND_ROWS  2

static const char *P_TEXTS[PARENT_ROWS]  = { "alpha", "beta", "gamma" };
static const char *CH_TEXTS[CHILD_ROWS]  = { "alpha", "alpha", "beta", "delta" };
static const char *CH_NTEXTS[CHILD_ROWS] = { "n1", "n2", "n3", "n4" };   /* distinct: C_CAND is a candidate */
static const char *GR_TEXTS[GRAND_ROWS]  = { "alpha", "beta" };
static const char *DATES[CHILD_ROWS]     = { "20000101", "20000102", "20000103", "20000104" };

/* A [create] row whose parent is the root and whose child is the first
 * RTCHILD handle. tag 0 is a relation by record number. */
typedef struct
{
   const char *id;
   const char *expr;
   const char *tag;
   const char *covers;
} CREATEROW;

static const CREATEROW CREATES[] =
{
   { "c1",  "P_TEXT",       "C_TEXT",  "equal lengths" },
   { "c2",  "P_LONG",       "C_TEXT",  "expression longer than the key" },
   { "c3",  "P_SHORT",      "C_TEXT",  "expression shorter than the key" },
   { "c4",  "P_TEXT",       "C_NTEXT", "a non-null parent, a nullable tag: the +1" },
   { "c5",  "P_NTEXT",      "C_TEXT",  "a nullable parent, a non-null tag" },
   { "c6",  "P_NTEXT",      "C_NTEXT", "both nullable" },
   { "c7",  "P_TEXT",       "C_CAND",  "a candidate tag over a nullable field: no +1" },
   { "c8",  "P_TEXT",       "C_UPPER", "a computed character tag" },
   { "c9",  "P_TEXT",       "C_LEFT",  "a key shorter than the expression" },
   { "c10", "P_TEXT",       "C_GEN",   "a GENERAL key, twice the expression's length" },
   { "c11", "P_NUM",        "C_NUM",   "numeric against numeric" },
   { "c12", "P_NUM4",       "C_NUM",   "another width, the same type" },
   { "c13", "VAL(P_TEXT)",  "C_NUM",   "r4numDoub against r4num" },
   { "c14", "P_INT",        "C_NUM",   "integer against numeric" },
   { "c15", "P_NUM",        "C_INT",   "numeric against integer" },
   { "c16", "P_INT",        "C_INT",   "integer against integer" },
   { "c17", "P_DATE",       "C_DATE",  "date against date" },
   { "c18", "DTOS(P_DATE)", "C_TEXT",  "a character expression from a date" },
   { "c19", "P_TEXT",       "C_NUM",   "character against numeric" },
   { "c20", "P_INT",        0,         "by record number, an integer expression" },
   { "c21", "P_TEXT",       0,         "by record number, a character expression" },
   { "c26", "NOSUCH",       "C_TEXT",  "the parent expression does not parse" },
   { "c27", "RTGRAND->GR_TEXT", "C_TEXT", "a parent expression naming another open table" },
   /* Added before step 015 closed: c4 and c7 cannot tell the null-marker rules apart, because the
    * key's length cuts the result either way. A four-character parent can. */
   { "c28", "P_SHORT",      "C_NTEXT", "the +1, short enough not to be cut by the key" },
   { "c29", "P_SHORT",      "C_CAND",  "no +1 against a candidate tag, short enough to show it" },
};

/* The [create] rows whose node [matchlen] exercises. */
static const char *MATCHLEN_ROWS[] = { "c1", "c4", "c5", "c7", "c9", "c10", "c11", "c17", "c20" };

typedef struct
{
   const char *id;
   const char *expr;
   const char *covers;
} EXPRROW;

static const EXPRROW ALIASES[] =
{
   { "a1", "RTCHILD->CH_TEXT",           "another table, arrow" },
   { "a2", "rtchild.ch_text",            "another table, dot, lower case" },
   { "a3", "RTPARENT->P_TEXT",           "the own alias" },
   { "a4", "NOSUCH->P_TEXT",             "an unknown arrow alias" },
   { "a5", "NOSUCH.P_TEXT",              "an unknown dotted alias" },
   { "a6", "RTCHILD->RECNO()",           "RECNO() after an alias" },
   { "a7", "RTCHILD->CH_TEXT + P_TEXT",  "two tables in one expression" },
};

static const EXPRROW TAGEXPRS[] =
{
   { "t1", "RTPARENT->P_TEXT",   "another open table in a tag" },
   { "t2", "RTSCRATCH->S_TEXT",  "the own alias in a tag" },
};

static const EXPRROW QUERIES[] =
{
   { "q1", "RTCHILD->CH_TEXT = \"A\"",   "a table outside the relation" },
   { "q2", "RTPARENT->P_TEXT = \"A\"",   "the own alias" },
};

/* ------------------------------------------------------------ the tables */

static int appendText( DATA4 *data, int field, const char *text )
{
   f4assign( d4fieldJ( data, field ), text );
   return 0;
}

static int createParent( CODE4 *cb, const char *outDir )
{
   static FIELD4INFO fields[] =
   {
      /* name             type  len  dec  nulls */
      { (char *)"P_NUM",   'N',   6,   2,   0 },
      { (char *)"P_NUM4",  'N',   4,   0,   0 },
      { (char *)"P_TEXT",  'C',  10,   0,   0 },
      { (char *)"P_LONG",  'C',  14,   0,   0 },
      { (char *)"P_SHORT", 'C',   4,   0,   0 },
      { (char *)"P_NTEXT", 'C',   8,   0,   r4null },
      { (char *)"P_DATE",  'D',   8,   0,   0 },
      { (char *)"P_INT",   'I',   4,   0,   0 },
      { 0, 0, 0, 0, 0 }
   };

   char path[520];
   DATA4 *data;
   int i;

   sprintf( path, "%s\\RTPARENT.DBF", outDir );
   data = d4create( cb, path, fields, 0 );
   if ( data == 0 )
      return fail( cb, "d4create RTPARENT.DBF" );

   for ( i = 0; i < PARENT_ROWS; i++ )
   {
      if ( d4appendStart( data, 0 ) < 0 )  { d4close( data ); return fail( cb, "d4appendStart" ); }
      d4blank( data );

      f4assignDouble( d4fieldJ( data, 1 ), 1.25 * ( i + 1 ) );
      f4assignLong  ( d4fieldJ( data, 2 ), (long)( i + 1 ) );
      appendText( data, 3, P_TEXTS[i] );
      appendText( data, 4, P_TEXTS[i] );
      appendText( data, 5, P_TEXTS[i] );
      appendText( data, 6, P_TEXTS[i] );
      f4assign      ( d4fieldJ( data, 7 ), DATES[i] );
      f4assignInt   ( d4fieldJ( data, 8 ), i + 1 );

      if ( d4append( data ) < 0 )          { d4close( data ); return fail( cb, "d4append" ); }
   }

   return finish( cb, data, outDir, "RTPARENT.DBF" );
}

static int createChild( CODE4 *cb, const char *outDir )
{
   static FIELD4INFO fields[] =
   {
      /* name              type  len  dec  nulls */
      { (char *)"CH_NUM",   'N',   6,   2,   0 },
      { (char *)"CH_TEXT",  'C',  10,   0,   0 },
      { (char *)"CH_NTEXT", 'C',   8,   0,   r4null },
      { (char *)"CH_DATE",  'D',   8,   0,   0 },
      { (char *)"CH_INT",   'I',   4,   0,   0 },
      { 0, 0, 0, 0, 0 }
   };

   /* name         expression          filter  unique        descending */
   static TAG4INFO machineTags[] =
   {
      { (char *)"C_NUM",   (char *)"CH_NUM",           0, 0,            0 },
      { (char *)"C_TEXT",  (char *)"CH_TEXT",          0, 0,            0 },
      { (char *)"C_NTEXT", (char *)"CH_NTEXT",         0, 0,            0 },
      { (char *)"C_CAND",  (char *)"CH_NTEXT",         0, r4candidate,  0 },
      { (char *)"C_UPPER", (char *)"UPPER(CH_TEXT)",   0, 0,            0 },
      { (char *)"C_DATE",  (char *)"CH_DATE",          0, 0,            0 },
      { (char *)"C_INT",   (char *)"CH_INT",           0, 0,            0 },
      { (char *)"C_LEFT",  (char *)"LEFT(CH_TEXT,4)",  0, 0,            0 },
      { 0, 0, 0, 0, 0 }
   };

   static TAG4INFO generalTag[] =
   {
      { (char *)"C_GEN", (char *)"CH_TEXT", 0, 0, 0 },
      { 0, 0, 0, 0, 0 }
   };

   char path[520];
   DATA4 *data;
   INDEX4 *index;
   int i, rc;

   sprintf( path, "%s\\RTCHILD.DBF", outDir );

   /* cp1252 selects GENERAL's cp1252 array when C_GEN is created, as in
    * case-cdxcoll.cpp; restored at once. */
   c4setCodePage( cb, cp1252 );
   data = d4create( cb, path, fields, 0 );
   c4setCodePage( cb, cp0 );
   if ( data == 0 )
      return fail( cb, "d4create RTCHILD.DBF" );

   for ( i = 0; i < CHILD_ROWS; i++ )
   {
      if ( d4appendStart( data, 0 ) < 0 )  { d4close( data ); return fail( cb, "d4appendStart" ); }
      d4blank( data );

      f4assignDouble( d4fieldJ( data, 1 ), 1.25 * ( i + 1 ) );
      appendText( data, 2, CH_TEXTS[i] );
      appendText( data, 3, CH_NTEXTS[i] );
      f4assign      ( d4fieldJ( data, 4 ), DATES[i] );
      f4assignInt   ( d4fieldJ( data, 5 ), i + 1 );

      if ( d4append( data ) < 0 )          { d4close( data ); return fail( cb, "d4append" ); }
   }

   index = i4create( data, 0, machineTags );
   if ( index == 0 )
   {
      d4close( data );
      return fail( cb, "i4create RTCHILD.cdx" );
   }

   c4setCollatingSequence( cb, sort4general );
   rc = i4tagAdd( index, generalTag );
   c4setCollatingSequence( cb, sort4machine );
   if ( rc < 0 )
   {
      d4close( data );
      return fail( cb, "i4tagAdd C_GEN" );
   }

   rc = finish( cb, data, outDir, "RTCHILD.DBF" );
   if ( rc == 0 )
      rc = dumpIndex( cb, outDir, "RTCHILD.DBF", "RTCHILD.cdx" );
   return rc;
}

static int createGrand( CODE4 *cb, const char *outDir )
{
   static FIELD4INFO fields[] =
   {
      { (char *)"GR_TEXT", 'C', 10, 0, 0 },
      { 0, 0, 0, 0, 0 }
   };

   static TAG4INFO tags[] =
   {
      { (char *)"G_TEXT", (char *)"GR_TEXT", 0, 0, 0 },
      { 0, 0, 0, 0, 0 }
   };

   char path[520];
   DATA4 *data;
   INDEX4 *index;
   int i, rc;

   sprintf( path, "%s\\RTGRAND.DBF", outDir );
   data = d4create( cb, path, fields, 0 );
   if ( data == 0 )
      return fail( cb, "d4create RTGRAND.DBF" );

   for ( i = 0; i < GRAND_ROWS; i++ )
   {
      if ( d4appendStart( data, 0 ) < 0 )  { d4close( data ); return fail( cb, "d4appendStart" ); }
      d4blank( data );
      appendText( data, 1, GR_TEXTS[i] );
      if ( d4append( data ) < 0 )          { d4close( data ); return fail( cb, "d4append" ); }
   }

   index = i4create( data, 0, tags );
   if ( index == 0 )
   {
      d4close( data );
      return fail( cb, "i4create RTGRAND.cdx" );
   }

   rc = finish( cb, data, outDir, "RTGRAND.DBF" );
   if ( rc == 0 )
      rc = dumpIndex( cb, outDir, "RTGRAND.DBF", "RTGRAND.cdx" );
   return rc;
}

/* -------------------------------------------------------------- the dump */

typedef struct
{
   DATA4 *parent;
   DATA4 *child;
   DATA4 *child2;    /* the second RTCHILD handle, while it is open */
   DATA4 *grand;
} HANDLES;

/* The error code, reset: every refusal is recorded and then forgotten, or the
 * next call would see it pending. */
static int takeError( CODE4 *cb )
{
   int code = (int)error4code( cb );
   error4set( cb, 0 );
   return code;
}

static const char *handleName( const HANDLES *h, const DATA4 *d )
{
   if ( d == h->parent ) return "RTPARENT";
   if ( d == h->child )  return "RTCHILD#1";
   if ( d == h->child2 ) return "RTCHILD#2";
   if ( d == h->grand )  return "RTGRAND";
   return "?";
}

static void writeExpr( FILE *fp, const char *expr )
{
   fprintf( fp, " expr=" );
   dumpEscapedBytes( fp, expr, (unsigned long)strlen( expr ) );
}

/* One createSlave and its result. Returns the node, or 0 when refused. */
static RELATE4 *createRow( FILE *fp, CODE4 *cb, const char *id, RELATE4 *under, const char *underName,
                           DATA4 *child, const char *childName, const char *expr, const char *tagName )
{
   TAG4 *tag = tagName ? d4tag( child, tagName ) : 0;
   RELATE4 *node;
   int code;

   fprintf( fp, "%s parent=%s child=%s", id, underName, childName );
   writeExpr( fp, expr );
   fprintf( fp, " tag=%s", tagName ? tagName : "none" );

   if ( tagName && tag == 0 )
   {
      fprintf( fp, " result=NO-SUCH-TAG\n" );
      takeError( cb );
      return 0;
   }

   node = relate4createSlave( under, child, expr, tag );
   code = takeError( cb );

   if ( node == 0 )
      fprintf( fp, " result=refused errorCode=%d\n", code );
   else
      fprintf( fp, " result=ok type=%d action=%d matchLen=%d%s\n",
               node->relationType, node->errorAction, node->matchLen,
               code != 0 ? " PENDING-ERROR" : "" );

   return node;
}

static const CREATEROW *findCreate( const char *id )
{
   int i;
   for ( i = 0; i < (int)( sizeof( CREATES ) / sizeof( CREATES[0] ) ); i++ )
      if ( strcmp( CREATES[i].id, id ) == 0 )
         return &CREATES[i];
   return 0;
}

static void matchLenCall( FILE *fp, CODE4 *cb, const char *id, RELATE4 *node, int n, int *result )
{
   int rc = relate4matchLen( node, n );
   int code = takeError( cb );

   fprintf( fp, "%s n=%d", id, n );
   if ( code != 0 )
      fprintf( fp, " result=refused errorCode=%d\n", code );
   else
      fprintf( fp, " result=%d\n", rc );

   if ( result )
      *result = code != 0 ? -1 : rc;
}

static void parseRow( FILE *fp, CODE4 *cb, const HANDLES *h, const char *id, const char *expr )
{
   EXPR4 *e = expr4parse( h->parent, expr );
   int code = takeError( cb );
   int i;

   fprintf( fp, "%s", id );
   writeExpr( fp, expr );

   if ( e == 0 )
   {
      fprintf( fp, " result=refused errorCode=%d\n", code );
      return;
   }

   fprintf( fp, " result=ok type=%d len=%d fields=", expr4type( e ), expr4len( e ) );
   {
      int any = 0;
      for ( i = 0; i < e->infoN; i++ )
      {
         FIELD4 *f = e->info[i].fieldPtr;
         if ( f == 0 )
            continue;
         fprintf( fp, "%s%s.%s", any ? "," : "", handleName( h, f->data ), f4name( f ) );
         any = 1;
      }
      if ( !any )
         fprintf( fp, "none" );
   }
   fprintf( fp, "%s\n", code != 0 ? " PENDING-ERROR" : "" );
   expr4free( e );
}

static DATA4 *openSecondChild( CODE4 *cb, const char *outDir )
{
   char path[520];
   int old = cb->singleOpen;
   DATA4 *d;

   sprintf( path, "%s\\RTCHILD.DBF", outDir );
   cb->singleOpen = OPEN4DENY_NONE;
   d = d4open( cb, path );
   cb->singleOpen = old;
   return d;
}

static int tagExprRows( FILE *fp, CODE4 *cb, const char *outDir )
{
   static FIELD4INFO fields[] =
   {
      { (char *)"S_TEXT", 'C', 10, 0, 0 },
      { 0, 0, 0, 0, 0 }
   };

   char dir[520], path[520], cdx[520];
   DATA4 *scratch;
   int i;

   /* A directory of its own, which copy-corpus.bat never looks into. */
   sprintf( dir, "%s\\scratch", outDir );
   _mkdir( dir );
   sprintf( path, "%s\\RTSCRATCH.DBF", dir );
   sprintf( cdx, "%s\\RTSCRATCH.cdx", dir );

   scratch = d4create( cb, path, fields, 0 );
   if ( scratch == 0 )
      return fail( cb, "d4create RTSCRATCH.DBF" );

   fprintf( fp, "[tagexpr]\n" );
   for ( i = 0; i < (int)( sizeof( TAGEXPRS ) / sizeof( TAGEXPRS[0] ) ); i++ )
   {
      TAG4INFO tag[2];
      INDEX4 *index;
      int code;

      memset( tag, 0, sizeof( tag ) );
      tag[0].name = (char *)"T";
      tag[0].expression = (char *)TAGEXPRS[i].expr;

      index = i4create( scratch, 0, tag );
      code = takeError( cb );

      fprintf( fp, "%s", TAGEXPRS[i].id );
      writeExpr( fp, TAGEXPRS[i].expr );
      if ( index == 0 )
         fprintf( fp, " result=refused errorCode=%d\n", code );
      else
      {
         fprintf( fp, " result=ok%s\n", code != 0 ? " PENDING-ERROR" : "" );
         i4close( index );
         remove( cdx );
      }
   }

   d4close( scratch );
   remove( path );
   remove( cdx );
   _rmdir( dir );
   return 0;
}

static int dumpRelateTree( CODE4 *cb, const char *outDir )
{
   char path[520];
   HANDLES h;
   FILE *fp;
   RELATE4 *root, *node, *n1, *n23;
   int i, rc = 0;

   memset( &h, 0, sizeof( h ) );

   sprintf( path, "%s\\RTPARENT.DBF", outDir );  h.parent = d4open( cb, path );
   sprintf( path, "%s\\RTCHILD.DBF", outDir );   h.child  = d4open( cb, path );
   sprintf( path, "%s\\RTGRAND.DBF", outDir );   h.grand  = d4open( cb, path );
   if ( h.parent == 0 || h.child == 0 || h.grand == 0 )
   {
      code4close( cb );
      return fail( cb, "d4open RELTREE tables" );
   }

   sprintf( path, "%s\\RELTREE.relate.dump.txt", outDir );
   fp = fopen( path, "wb" );
   if ( fp == 0 )
   {
      code4close( cb );
      return fail( cb, "fopen RELTREE.relate.dump.txt" );
   }

   fprintf( fp, "# CodeBase.NET corpus relation-tree dump\n" );
   fprintf( fp, "# Generated by test-files-generator from the original CodeBase C library.\n" );
   fprintf( fp, "# Do not edit by hand; regenerate instead.\n" );
   fprintf( fp, "# relationType: 108 exact, 109 scan, 110 approx; errorAction: 105 blank, 106 skip, 107 terminate.\n" );

   /* ---------------------------------------------------------- [create] */
   fprintf( fp, "[create]\n" );
   for ( i = 0; i < (int)( sizeof( CREATES ) / sizeof( CREATES[0] ) ); i++ )
   {
      root = relate4init( h.parent );
      createRow( fp, cb, CREATES[i].id, root, "root", h.child, "RTCHILD#1", CREATES[i].expr, CREATES[i].tag );
      relate4free( root, 0 );
      takeError( cb );
   }

   /* The root offered as its own child. */
   root = relate4init( h.parent );
   createRow( fp, cb, "c22", root, "root", h.parent, "RTPARENT", "P_TEXT", 0 );
   relate4free( root, 0 );

   /* One deeper tree: a grandchild, a duplicate two levels down, and a second
    * handle on the child's file beside the first. */
   root = relate4init( h.parent );
   n1  = createRow( fp, cb, "c23.base", root, "root", h.child, "RTCHILD#1", "P_TEXT", "C_TEXT" );
   n23 = n1 ? createRow( fp, cb, "c23", n1, "c23.base", h.grand, "RTGRAND", "CH_TEXT", "G_TEXT" ) : 0;
   if ( n23 )
      createRow( fp, cb, "c24", n23, "c23", h.child, "RTCHILD#1", "GR_TEXT", "C_TEXT" );

   h.child2 = openSecondChild( cb, outDir );
   if ( h.child2 == 0 )
      fprintf( fp, "c25 result=SECOND-OPEN-REFUSED errorCode=%d\n", takeError( cb ) );
   else
   {
      createRow( fp, cb, "c25", root, "root", h.child2, "RTCHILD#2", "P_TEXT", "C_TEXT" );
      d4close( h.child2 );
      h.child2 = 0;
   }
   relate4free( root, 0 );
   takeError( cb );

   /* -------------------------------------------------------- [matchlen] */
   fprintf( fp, "[matchlen]\n" );
   for ( i = 0; i < (int)( sizeof( MATCHLEN_ROWS ) / sizeof( MATCHLEN_ROWS[0] ) ); i++ )
   {
      const CREATEROW *row = findCreate( MATCHLEN_ROWS[i] );
      int base = -1;

      root = relate4init( h.parent );
      node = relate4createSlave( root, h.child, row->expr, row->tag ? d4tag( h.child, row->tag ) : 0 );
      if ( node == 0 )
      {
         fprintf( fp, "%s result=CREATE-REFUSED errorCode=%d\n", row->id, takeError( cb ) );
         relate4free( root, 0 );
         continue;
      }

      matchLenCall( fp, cb, row->id, node, -1, &base );
      matchLenCall( fp, cb, row->id, node, 0, 0 );
      matchLenCall( fp, cb, row->id, node, 3, 0 );
      if ( base > 0 )
      {
         matchLenCall( fp, cb, row->id, node, base, 0 );
         matchLenCall( fp, cb, row->id, node, base + 1, 0 );
      }
      matchLenCall( fp, cb, row->id, node, 50, 0 );

      relate4free( root, 0 );
      takeError( cb );
   }

   root = relate4init( h.parent );
   matchLenCall( fp, cb, "root", root, 5, 0 );
   relate4free( root, 0 );

   /* -------------------------------------------------------- [defaults] */
   fprintf( fp, "[defaults]\n" );
   root = relate4init( h.parent );
   node = relate4createSlave( root, h.child, "P_TEXT", d4tag( h.child, "C_TEXT" ) );
   if ( node == 0 )
      fprintf( fp, "c1 result=CREATE-REFUSED errorCode=%d\n", takeError( cb ) );
   else
   {
      static const int TYPES[]   = { relate4scan, relate4approx, relate4exact };
      static const int ACTIONS[] = { relate4skipRec, relate4terminate, relate4blank };
      int k;

      fprintf( fp, "c1 type=%d action=%d matchLen=%d\n", node->relationType, node->errorAction, node->matchLen );
      for ( k = 0; k < 3; k++ )
      {
         int old = relate4type( node, TYPES[k] );
         fprintf( fp, "c1 setType=%d old=%d errorCode=%d\n", TYPES[k], old, takeError( cb ) );
      }
      for ( k = 0; k < 3; k++ )
      {
         int old = relate4errorAction( node, ACTIONS[k] );
         fprintf( fp, "c1 setAction=%d old=%d errorCode=%d\n", ACTIONS[k], old, takeError( cb ) );
      }
   }
   relate4free( root, 0 );
   takeError( cb );

   /* ----------------------------------------------------------- [alias] */
   fprintf( fp, "[alias]\n" );
   for ( i = 0; i < (int)( sizeof( ALIASES ) / sizeof( ALIASES[0] ) ); i++ )
      parseRow( fp, cb, &h, ALIASES[i].id, ALIASES[i].expr );

   h.child2 = openSecondChild( cb, outDir );
   if ( h.child2 == 0 )
      fprintf( fp, "a8 result=SECOND-OPEN-REFUSED errorCode=%d\n", takeError( cb ) );
   else
   {
      parseRow( fp, cb, &h, "a8", "RTCHILD->CH_TEXT" );
      d4close( h.child2 );
      h.child2 = 0;
   }

   /* --------------------------------------------------------- [tagexpr] */
   if ( rc == 0 )
      rc = tagExprRows( fp, cb, outDir );
   takeError( cb );   /* closing and deleting the scratch table must leave nothing pending */

   /* ----------------------------------------------------------- [query] */
   fprintf( fp, "[query]\n" );
   for ( i = 0; i < (int)( sizeof( QUERIES ) / sizeof( QUERIES[0] ) ); i++ )
   {
      int qrc, code;

      root = relate4init( h.parent );
      fprintf( fp, "%s", QUERIES[i].id );
      writeExpr( fp, QUERIES[i].expr );
      if ( root == 0 )
      {
         /* relate4querySet on a null relation raises with no CODE4 to read
          * errOff from, which is a message box and a hung run. */
         fprintf( fp, " result=INIT-FAILED errorCode=%d\n", takeError( cb ) );
         continue;
      }

      qrc = relate4querySet( root, QUERIES[i].expr );
      code = takeError( cb );
      if ( code != 0 || qrc < 0 )
         fprintf( fp, " result=refused rc=%d errorCode=%d\n", qrc, code );
      else
         fprintf( fp, " result=ok\n" );

      relate4free( root, 0 );
      takeError( cb );
   }

   fclose( fp );
   code4close( cb );
   return rc;
}

/* ------------------------------------------------------------------- case */

int caseRelTree( CODE4 *cb, const char *outDir )
{
   int rc;

   printf( "RTPARENT/RTCHILD/RTGRAND.DBF (0x30 + CDX, the relation tree) ... " );

   cb->compatibility = 30;

   rc = createParent( cb, outDir );
   if ( rc == 0 ) rc = createChild( cb, outDir );
   if ( rc == 0 ) rc = createGrand( cb, outDir );
   if ( rc == 0 ) rc = dumpRelateTree( cb, outDir );

   if ( rc == 0 )
      printf( "3 tables, RELTREE.relate.dump.txt\n" );
   return rc;
}
