using System.Text.Json;
using System.Xml;

namespace OneStrokeRoute;

internal static class Program
{
    private const string Usage = "Usage: one-stroke-route <drawing.json> <route.svg>";

    private static int Main(string[] args)
    {
        if (args is ["--help"] or ["-h"])
        {
            Console.WriteLine(Usage);
            return 0;
        }

        if (args.Length != 2)
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }

        try
        {
            var inputPath = Path.GetFullPath(args[0]);
            var outputPath = Path.GetFullPath(args[1]);
            ArgumentException.ThrowIfNullOrEmpty(Path.GetFileName(outputPath), nameof(outputPath));

            var pathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (string.Equals(inputPath, outputPath, pathComparison))
            {
                throw new ArgumentException("Choose an output path different from the input path.");
            }

            Drawing drawing;
            using (var input = File.OpenRead(inputPath))
            {
                drawing = DrawingJson.Read(input);
            }

            var route = RouteSolver.Solve(drawing);
            ExportRoute(outputPath, drawing, route);

            Console.WriteLine(FormattableString.Invariant(
                $"{route.Steps.Count} steps, original cost {route.OriginalCost:G8}, retracing cost {route.RetraceCost:G8}, total cost {route.TotalCost:G8}"));
            Console.WriteLine(outputPath);
            return 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException or JsonException or XmlException)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }

    private static void ExportRoute(string outputPath, Drawing drawing, Route route)
    {
        var directory = Path.GetDirectoryName(outputPath)!;
        Directory.CreateDirectory(directory);
        var temporaryPath = Path.Combine(directory, Path.GetRandomFileName());
        var output = File.Open(temporaryPath, FileMode.CreateNew, FileAccess.Write);

        try
        {
            using (output)
            {
                SvgRouteWriter.Write(output, drawing, route);
            }

            File.Move(temporaryPath, outputPath, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }
}
