*===========================================================================
*  vfprelno.prg -- how Visual FoxPro reads a number out of text, and what a
*                  relation by record number does with an odd value
*                  (step 016's close; ADR-44)
*
*  CodeBase reads a relation's record number with expr4double, which takes a
*  character value through c4atod -- whose body is not in the source drop, so
*  what "12abc" gives is unknown. This asks Visual FoxPro the two questions
*  the port has to answer:
*
*    [val]       VAL() of text with something after the number, and around it
*    [relation]  SET RELATION into a table with no controlling index -- a
*                relation by record number -- with the parent expression
*                character, fractional, zero, negative and past the end:
*                where the child lands, or the error
*
*  It writes VFPRELNO.vfp.dump.txt and nothing else; the tables are cursors.
*
*      DO vfprelno.prg [WITH "D:\some\where\out"]
*  or, unattended, from the host:  run-in-vm.ps1 -Script vfprelno.prg -TimeoutSeconds 120
*===========================================================================

LPARAMETERS tcOutDir

LOCAL lcOut, lcSelf
PRIVATE pnH

SET TALK OFF
SET SAFETY OFF
SET EXCLUSIVE ON
SET DELETED OFF
SET CPDIALOG OFF
CLOSE TABLES ALL
SET DECIMALS TO 2

lcSelf = SYS(16, 0)
IF EMPTY(m.lcSelf)
   lcSelf = SYS(16)
ENDIF
lcOut = IIF(EMPTY(m.tcOutDir), ADDBS(JUSTPATH(m.lcSelf)) + "out", m.tcOutDir)
lcOut = ADDBS(m.lcOut)
IF !DIRECTORY(m.lcOut)
   MD (m.lcOut)
ENDIF

pnH = FCREATE(m.lcOut + "VFPRELNO.vfp.dump.txt")
IF m.pnH < 0
   ERROR "cannot create VFPRELNO.vfp.dump.txt"
ENDIF

DO Put WITH "# CodeBase.NET VFP oracle: a number read from text, and a relation by record number"
DO Put WITH "# Written by test-files-generator/vfp/vfprelno.prg in Visual FoxPro 9."
DO Put WITH "# Do not edit by hand; re-run the script in the VM instead."
DO Put WITH "producer     " + '"' + VERSION(1) + '"'
DO Put WITH ""

*-- [val] ------------------------------------------------------------------
DO Put WITH "[val]"
DO Probe WITH 'VAL("12")', "control"
DO Probe WITH 'VAL("12abc")', "a number, then letters"
DO Probe WITH 'VAL("12 abc")', "a number, a blank, letters"
DO Probe WITH 'VAL("  12.70")', "leading blanks, as a numeric field's text"
DO Probe WITH 'VAL("2.7xyz")', "a fraction, then letters"
DO Probe WITH 'VAL("-1abc")', "a sign"
DO Probe WITH 'VAL("abc12")', "letters first"
DO Probe WITH 'VAL("beta")', "no digits at all"
DO Probe WITH 'VAL("")', "empty"
DO Probe WITH 'VAL("1e3x")', "an exponent"
DO Probe WITH 'VAL("1,5")', "a comma"
DO Put WITH ""

*-- [relation] -------------------------------------------------------------
*-- The child: five records, no index, so a relation into it is by record number.
CREATE CURSOR RELCHILD (C_NAME C(8))
INSERT INTO RELCHILD VALUES ("one")
INSERT INTO RELCHILD VALUES ("two")
INSERT INTO RELCHILD VALUES ("three")
INSERT INTO RELCHILD VALUES ("four")
INSERT INTO RELCHILD VALUES ("five")

*-- The parent: one record per case, each field a kind of value.
CREATE CURSOR RELPARENT (P_TEXT C(8), P_NUM N(8,2), P_INT I)
INSERT INTO RELPARENT VALUES ("2",      2,    2)
INSERT INTO RELPARENT VALUES ("12abc",  2.7,  0)
INSERT INTO RELPARENT VALUES ("3x",     0,   -1)
INSERT INTO RELPARENT VALUES ("beta",  -1,    5)
INSERT INTO RELPARENT VALUES ("",       6,    6)

DO Put WITH "[relation]"
DO Relate WITH "P_NUM", "numeric: 2, 2.7, 0, -1, count + 1"
DO Relate WITH "P_INT", "integer: 2, 0, -1, 5, count + 1"
DO Relate WITH "P_TEXT", "character: a number, a number then letters, letters, blank"
DO Relate WITH "VAL(P_TEXT)", "character through VAL"
DO Put WITH ""

= FCLOSE(m.pnH)
CLOSE TABLES ALL
RETURN


*-- One relation expression, every parent record: where the child lands, or the error.
PROCEDURE Relate(tcExpr, tcNote)
   LOCAL loEx, lnRec, llSet
   DO Put WITH "  ; " + m.tcExpr + " -- " + m.tcNote
   SELECT RELPARENT
   SET RELATION TO
   llSet = .F.
   TRY
      SET RELATION TO &tcExpr INTO RELCHILD
      DO Put WITH "  " + PADR(m.tcExpr, 14) + " set"
      llSet = .T.
   CATCH TO loEx
      DO Put WITH "  " + PADR(m.tcExpr, 14) + " set raises " + TRANSFORM(loEx.ErrorNo) + " " + loEx.Message
   ENDTRY
   IF !m.llSet
      RETURN
   ENDIF
   FOR lnRec = 1 TO RECCOUNT("RELPARENT")
      TRY
         GO (m.lnRec) IN RELPARENT
         DO Put WITH "  " + PADR(m.tcExpr, 14) + " parent " + TRANSFORM(m.lnRec) + ;
            " -> child " + TRANSFORM(RECNO("RELCHILD")) + ;
            " eof=" + IIF(EOF("RELCHILD"), "1", "0") + ;
            " name=" + '"' + RELCHILD.C_NAME + '"'
      CATCH TO loEx
         DO Put WITH "  " + PADR(m.tcExpr, 14) + " parent " + TRANSFORM(m.lnRec) + ;
            " raises " + TRANSFORM(loEx.ErrorNo) + " " + loEx.Message
      ENDTRY
   ENDFOR
   SELECT RELPARENT
   SET RELATION TO
ENDPROC


PROCEDURE Probe(tcExpr, tcNote)
   LOCAL luVal, lcShown, loEx
   TRY
      luVal = EVALUATE(m.tcExpr)
      lcShown = "-> " + Shown(m.luVal)
   CATCH TO loEx
      lcShown = "raises " + TRANSFORM(loEx.ErrorNo) + " " + loEx.Message
   ENDTRY
   DO Put WITH "  " + PADR(m.tcExpr, 22) + " " + m.lcShown + ;
      IIF(EMPTY(m.tcNote), "", "   ; " + m.tcNote)
ENDPROC


FUNCTION Shown(tuVal)
   DO CASE
   CASE ISNULL(m.tuVal)
      RETURN ".NULL. (" + VARTYPE(m.tuVal, .T.) + ")"
   CASE VARTYPE(m.tuVal) $ "NFBIY"
      RETURN ALLTRIM(STR(m.tuVal, 25, 12)) + " (" + VARTYPE(m.tuVal) + ")"
   OTHERWISE
      RETURN TRANSFORM(m.tuVal) + " (" + VARTYPE(m.tuVal) + ")"
   ENDCASE
ENDFUNC


*-- LF line endings, matching the C generator's dumps.
PROCEDURE Put(tcText)
   = FWRITE(m.pnH, m.tcText + CHR(10))
ENDPROC
