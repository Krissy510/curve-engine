using CurveEngine.Export;

// Writes the chart data as JSON: dotnet run --project src/CurveEngine.Export -- chart.json
if (args.Length != 1 || string.IsNullOrWhiteSpace(args[0]))
{
    Console.WriteLine("Usage: dotnet run --project src/CurveEngine.Export -- <output file>");
    return 1;
}

try
{
    File.WriteAllText(args[0], ChartExporter.ToJson(ChartExporter.Build()));
}
catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
{
    Console.WriteLine($"Could not write the chart data: {exception.Message}");
    return 1;
}

Console.WriteLine($"Wrote {args[0]}. All quotes are synthetic.");
return 0;
