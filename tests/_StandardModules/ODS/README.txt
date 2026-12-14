ODS — revision according to ODS.pas.pdf

Files:
  ODS.pas           revised module (UTF-8 BOM)
  TestODS.pas       PascalABC.NET regression tests
  fixtures/         generated ZIP/ODS test inputs, including deliberately invalid files
  GenerateFixtures.py   optional fixture regeneration (Python 3, stdlib only)

Run TestODS.pas with PascalABC.NET from this directory (fixtures/ must be
relative to the program working directory). Repeat under both the .NET
Framework and .NET 10 builds. The Pascal code was statically reviewed,
but PascalABC.NET and its runtimes were not available in the authoring
environment; no Pascal compilation or execution is claimed.

Contract:
  ReadODS defaults to sheet index 0; names are case-sensitive (ordinal).
  GetODSSheetNames returns sheets in XML order; ReadODSSheets includes empty sheets.
  The table is the minimal rectangle from A1 enclosing nonempty values.
  Empty cells are '', including covered cells and internal padding.
  A completely empty sheet is a zero-length array. Empty text is not data.
  Repeated rows are independently mutable arrays.
  Numeric/percent/currency strings use the stored office:value; boolean
  strings are true/false; date/time strings retain ODF lexical form.
  Text paragraphs are separated by LF; text:s, text:tab and text:line-break
  are decoded; office:string-value has precedence when present.
  Formula evaluation, formatting, styles, and full ODF schema validation
  are deliberately out of scope. A formula with no stored value/text is empty.
  Integer conversions accept exact integral decimal/scientific notation;
  fractions and values outside Int32 are rejected without rounding.
  Real conversions use invariant culture, reject NaN/infinity/overflow.
  Empty cells and unparseable numbers raise FormatException with zero-based
  sheet/row/column. There is no implicit default value or zero substitution.
  Malformed ZIP/XML, missing content.xml, missing spreadsheet, missing or
  duplicate sheet names, invalid repeat counts raise exceptions.

Internal safety limits (not public API):
  content.xml: 64 MiB uncompressed entry size and 64 Mi XML characters
  per document; DTD and external XML resolution disabled.
  1,048,576 rows, 16,384 columns, 10,000,000 materialized cells per call
  (the cell budget is shared across all sheets in ReadODSSheets).
  1,000,000 characters per cell value, 32,000,000 characters of unique parsed
  cell runs per call (repetitions share immutable strings).
  128 levels of parsed text/row-container nesting; repeat counts are Int64.
  Trailing empty runs are not materialized, even beyond row/column limits.
  Limits are implementation choices; they may be adjusted after performance tests.

Migration from the old API:
  ReadODS(fileName) returning a dictionary -> ReadODSSheets(fileName)
  ReadODSAsInts -> ReadODSAsIntegers
  exCell / ReadODSAsCells removed, as recommended by the audit.
