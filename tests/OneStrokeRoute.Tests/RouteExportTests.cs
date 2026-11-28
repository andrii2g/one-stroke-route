using System.Globalization;
using System.Xml.Linq;
using Xunit;

namespace OneStrokeRoute.Tests;

public sealed class RouteExportTests
{
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";

    public static TheoryData<string, double, double, string[]> Samples => new()
    {
        { "unit-square.json", 4, 0, [] },
        { "square-diagonal.json", 4 + Math.Sqrt(2), Math.Sqrt(2), ["AC"] },
        { "weighted-hexagon.json", 56, 8, ["AB", "CD", "EH", "FH"] }
    };

    [Theory]
    [MemberData(nameof(Samples))]
    public void BundledDrawingExportsAnOptimalClosedWalk(
        string fileName, double originalCost, double retraceCost, string[] repeatedEdges)
    {
        using var input = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "samples", fileName));
        var drawing = DrawingJson.Read(input);

        AssertExport(drawing, originalCost, retraceCost, repeatedEdges);
    }

    [Fact]
    public void ParallelStrokesRemainDistinctInTheExport()
    {
        var drawing = new Drawing(
            [new Vertex("A", 0, 0), new Vertex("B", 1, 0)],
            [new Stroke("first", "A", "B", 1), new Stroke("second", "A", "B", 2)]);

        AssertExport(drawing, 3, 0, []);
    }

    private static void AssertExport(
        Drawing drawing, double originalCost, double retraceCost, string[] repeatedEdges)
    {
        var route = RouteSolver.Solve(drawing);
        AssertCost(originalCost, route.OriginalCost);
        AssertCost(retraceCost, route.RetraceCost);
        AssertCost(originalCost + retraceCost, route.TotalCost);

        using var output = new MemoryStream();
        SvgRouteWriter.Write(output, drawing, route);
        output.Position = 0;

        var document = XDocument.Load(output);
        var svg = Assert.IsType<XElement>(document.Root);
        Assert.Equal(Svg + "svg", svg.Name);

        var walk = Assert.Single(svg.Descendants(Svg + "g"), element => (string?)element.Attribute("id") == "walk");
        var steps = walk.Elements(Svg + "g").Select(ReadStep).ToArray();
        var edges = drawing.Edges.ToDictionary(edge => edge.Id, StringComparer.Ordinal);
        var vertices = drawing.Vertices.ToDictionary(vertex => vertex.Id, StringComparer.Ordinal);
        var usedEdges = new HashSet<string>(StringComparer.Ordinal);
        var usedInstances = new HashSet<int>();
        Assert.Equal(edges.Count + repeatedEdges.Length, steps.Length);

        for (var index = 0; index < steps.Length; index++)
        {
            var step = steps[index];
            Assert.Equal(index + 1, step.Number);
            Assert.Equal(step.To, steps[(index + 1) % steps.Length].From);
            Assert.True(usedInstances.Add(step.InstanceId), $"Edge instance {step.InstanceId} appears twice.");

            var edge = edges[step.EdgeId];
            Assert.True(
                (step.From == edge.From && step.To == edge.To) || (step.From == edge.To && step.To == edge.From),
                $"Step {step.Number} does not follow stroke {edge.Id}.");
            var from = vertices[edge.From];
            var to = vertices[edge.To];
            var dx = to.X - from.X;
            var dy = to.Y - from.Y;
            AssertCost(edge.Cost ?? Math.Sqrt(dx * dx + dy * dy), step.Cost);

            var isFirstVisit = usedEdges.Add(step.EdgeId);
            Assert.Equal(!isFirstVisit, step.IsRetrace);
        }

        Assert.Equal(edges.Keys.Order(StringComparer.Ordinal), usedEdges.Order(StringComparer.Ordinal));
        Assert.Equal(route.Steps.Select(step => step.InstanceId), steps.Select(step => step.InstanceId));
        Assert.Equal(
            repeatedEdges.Order(StringComparer.Ordinal),
            steps.Where(step => step.IsRetrace).Select(step => step.EdgeId).Order(StringComparer.Ordinal));
        AssertCost(retraceCost, steps.Where(step => step.IsRetrace).Sum(step => step.Cost));
        AssertCost(originalCost + retraceCost, steps.Sum(step => step.Cost));
    }

    private static ExportedStep ReadStep(XElement element) => new(
        int.Parse(RequiredAttribute(element, "data-step"), CultureInfo.InvariantCulture),
        int.Parse(RequiredAttribute(element, "data-instance-id"), CultureInfo.InvariantCulture),
        RequiredAttribute(element, "data-edge-id"),
        RequiredAttribute(element, "data-from"),
        RequiredAttribute(element, "data-to"),
        double.Parse(RequiredAttribute(element, "data-cost"), CultureInfo.InvariantCulture),
        bool.Parse(RequiredAttribute(element, "data-retrace")));

    private static string RequiredAttribute(XElement element, string name) =>
        (string?)element.Attribute(name) ?? throw new InvalidDataException($"Missing SVG attribute {name}.");

    private static void AssertCost(double expected, double actual)
    {
        const double tolerance = 1e-9;
        Assert.InRange(actual, expected - tolerance, expected + tolerance);
    }

    private sealed record ExportedStep(
        int Number, int InstanceId, string EdgeId, string From, string To, double Cost, bool IsRetrace);
}
