begin
  var e: IEnumerator<byte>;
  var b{@var b: byte@} := e.Current;
  e.Current{@property IEnumerator<byte>.Current: byte; readonly;@}.Print;
  var raw: System.Collections.IEnumerator;
  var item{@var item: Object@} := raw.Current;
end.
