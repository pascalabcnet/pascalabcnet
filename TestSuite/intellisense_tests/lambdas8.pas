begin
  System.Collections.Generic.Comparer&<byte>.Create(
    (b1{@параметр b1: byte@},b2)->
    begin
      Result := b2{@параметр b2: byte@}-b1;
    end
  )
end.