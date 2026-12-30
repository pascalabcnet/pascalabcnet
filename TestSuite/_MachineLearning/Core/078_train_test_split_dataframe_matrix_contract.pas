uses MLABC;

procedure CheckPart(df: DataFrame; X: Matrix; y: array of integer;
  regressionX: Matrix; regressionY: Vector);
begin
  Assert(df.RowCount = X.RowCount, 'Different partition sizes');
  Assert(df.RowCount = regressionX.RowCount, 'Different regression partition sizes');
  for var i := 0 to df.RowCount - 1 do
  begin
    Assert(df.Int(i, 'id') = X[i, 0], 'Row identity/order differs');
    Assert(df.Int(i, 'value') = X[i, 1], 'Features differ');
    Assert(df.Int(i, 'Class') = y[i], 'Class label is not aligned with row');
    Assert(X[i, 0] = regressionX[i, 0], 'Regression row identity/order differs');
    Assert(X[i, 1] = regressionX[i, 1], 'Regression features differ');
    Assert(df.Float(i, 'Target') = regressionY[i], 'Regression target is not aligned with row');
  end;
end;

begin
  var source := DataFrame.FromCsvText('''
id,value
0,10
1,20
2,30
3,40
4,50
5,60
6,70
7,80
8,90
9,100
''').WithColumnInt('Class', row -> row.Int('id') mod 3)
    .WithColumnFloat('Target', row -> row.Float('value') / 4);

  foreach var n in [2, 6, 10] do
    foreach var ratio in [0.01, 0.25, 0.5, 0.99] do
      foreach var splitSeed in [0, 1, 3, 42, 123] do
      begin
        var df := source.Head(n);
        var X := df.ToMatrix(['id', 'value']);
        var y := df.IntValues('Class');
        var regressionY := df.ToVector('Target');

        var (trainDf, testDf) := df.TrainTestSplit(ratio, seed := splitSeed);
        var (trainX, testX, trainY, testY) := Validation.TrainTestSplit(X, y, ratio, splitSeed);
        var (regTrainX, regTestX, regTrainY, regTestY) :=
          Validation.TrainTestSplit(X, regressionY, ratio, splitSeed);

        CheckPart(trainDf, trainX, trainY, regTrainX, regTrainY);
        CheckPart(testDf, testX, testY, regTestX, regTestY);
        Assert(trainDf.RowCount + testDf.RowCount = n);
        var seen := new integer[n];
        foreach var id in trainDf.IntValues('id') do seen[id] += 1;
        foreach var id in testDf.IntValues('id') do seen[id] += 1;
        foreach var count in seen do Assert(count = 1, 'Row omitted or repeated');
      end;

  var (orderedTrain, orderedTest) := source.TrainTestSplit(0.3, shuffle := False, seed := 42);
  Assert(orderedTrain.IntValues('id').SequenceEqual([0, 1, 2, 3, 4, 5, 6]));
  Assert(orderedTest.IntValues('id').SequenceEqual([7, 8, 9]));
  Assert(source.IntValues('id').SequenceEqual(Arr(0..9)), 'Source order changed');
  Println('OK');
end.
