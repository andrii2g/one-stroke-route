using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace OneStrokeRoute;

public static class SvgRouteWriter
{
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";

    public static void Write(Stream output, Drawing drawing, Route route)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(drawing);
        ArgumentNullException.ThrowIfNull(route);

        var retracing = route.Steps.Where(step => step.IsRetrace)
            .GroupBy(step => step.EdgeId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key,
                group => (Count: group.Count(), Cost: group.Sum(step => step.Cost)), StringComparer.Ordinal);
        var repeatedStrokes = drawing.Edges.Where(edge => retracing.ContainsKey(edge.Id))
            .OrderBy(edge => edge.Id, StringComparer.Ordinal).ToArray();
        var points = ProjectVertices(drawing.Vertices);
        var start = route.Steps[0].From;

        var root = new XElement(Svg + "svg",
            new XAttribute("viewBox", $"0 0 1000 {Math.Max(648, 255 + 46L * repeatedStrokes.Length)}"),
            new XAttribute("role", "img"),
            new XAttribute("aria-labelledby", "route-title route-description"),
            new XElement(Svg + "title", new XAttribute("id", "route-title"), "Pen route"),
            new XElement(Svg + "desc", new XAttribute("id", "route-description"),
                "Follow the numbered arrows. Orange strokes have at least one extra pass."),
            new XElement(Svg + "style", Styles),
            new XElement(Svg + "rect", new XAttribute("class", "page"),
                new XAttribute("width", "100%"), new XAttribute("height", "100%")),
            Label(32, 62, "title", "Pen route"),
            Label(33, 92, "muted", $"{route.Steps.Count} steps · Start and finish at {Abbreviate(start, 30)}"),
            Metric(514, "Original cost", route.OriginalCost),
            Metric(675, "Retracing cost", route.RetraceCost, "extra-number"),
            Metric(836, "Total route cost", route.TotalCost),
            Box(32, 120, 660, 496, "card"),
            Box(48, 171, 628, 429, "drawing"),
            Line(new Point(55, 147), new Point(75, 147), "stroke"),
            Label(83, 151, "legend", "First pass"),
            Line(new Point(170, 147), new Point(190, 147), "stroke retraced"),
            Label(198, 151, "legend", "Retrace"),
            Dot(new Point(285, 147), 5, "start"),
            Label(298, 151, "legend", "Start / finish"),
            BuildStrokes(drawing.Edges, points, retracing.Keys),
            BuildWalk(route.Steps, points),
            new XElement(Svg + "g", drawing.Vertices.Select(vertex =>
                Dot(points[vertex.Id], vertex.Id == start ? 7 : 4, vertex.Id == start ? "start" : "vertex",
                    vertex.Id))),
            BuildRetraceSummary(repeatedStrokes, retracing));

        using var writer = XmlWriter.Create(output, new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            Indent = true,
            NewLineHandling = NewLineHandling.Entitize,
        });
        root.Save(writer);
    }

    private static XElement BuildStrokes(
        IReadOnlyList<Stroke> edges, IReadOnlyDictionary<string, Point> points, IEnumerable<string> repeatedIds)
    {
        var repeated = repeatedIds.ToHashSet(StringComparer.Ordinal);
        var strokes = new XElement(Svg + "g", new XAttribute("id", "drawing"));
        foreach (var edge in edges.Where(edge => repeated.Contains(edge.Id)))
        {
            strokes.Add(Line(points[edge.From], points[edge.To], "halo"));
        }

        foreach (var edge in edges.OrderBy(edge => repeated.Contains(edge.Id)))
        {
            var line = Line(points[edge.From], points[edge.To],
                repeated.Contains(edge.Id) ? "stroke retraced" : "stroke");
            line.Add(new XElement(Svg + "title", edge.Id));
            strokes.Add(line);
        }

        return strokes;
    }

    private static XElement BuildWalk(IReadOnlyList<RouteStep> steps, IReadOnlyDictionary<string, Point> points)
    {
        var walk = new XElement(Svg + "g", new XAttribute("id", "walk"));
        var counts = steps.GroupBy(SegmentKey).ToDictionary(group => group.Key, group => group.Count());
        var placed = new Dictionary<(string, string), int>();
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            var key = SegmentKey(step);
            var pass = placed.GetValueOrDefault(key);
            placed[key] = pass + 1;
            var from = points[step.From];
            var to = points[step.To];
            var deltaX = to.X - from.X;
            var deltaY = to.Y - from.Y;
            var length = double.Hypot(deltaX, deltaY);
            var along = counts[key] == 1 ? 0.5 : 0.35 + 0.3 * pass / (counts[key] - 1);
            var offset = counts[key] == 1 ? 16 : (pass - (counts[key] - 1) / 2.0) * 34;
            if (step.From != key.Item1)
            {
                along = 1 - along;
                offset = -offset;
            }

            var anchor = new Point(from.X + along * deltaX, from.Y + along * deltaY);
            var normalX = length == 0 ? 0 : -deltaY / length;
            var normalY = length == 0 ? 1 : deltaX / length;
            var marker = new Point(
                Math.Clamp(anchor.X + offset * normalX, 80, 644),
                Math.Clamp(anchor.Y + offset * normalY, 187, 584));
            var angle = Math.Atan2(deltaY, deltaX) * 180 / Math.PI;
            var number = (i + 1).ToString(CultureInfo.InvariantCulture);
            var markerWidth = 34 + 7 * number.Length;
            var tooltip = $"Step {number} · {step.EdgeId} · {step.From} → {step.To} · Cost {DisplayCost(step.Cost)}";
            walk.Add(new XElement(Svg + "g",
                new XAttribute("class", step.IsRetrace ? "step extra" : "step"),
                new XAttribute("data-step", number),
                new XAttribute("data-edge-id", step.EdgeId),
                new XAttribute("data-instance-id", step.InstanceId),
                new XAttribute("data-from", step.From),
                new XAttribute("data-to", step.To),
                new XAttribute("data-cost", step.Cost.ToString("R", CultureInfo.InvariantCulture)),
                new XAttribute("data-retrace", step.IsRetrace),
                new XElement(Svg + "title", tooltip),
                Line(anchor, marker, "leader"),
                Box(marker.X - markerWidth / 2.0, marker.Y - 11, markerWidth, 22, "badge", 11),
                Label(marker.X - 7, marker.Y + 4, "step-number", number),
                new XElement(Svg + "path", new XAttribute("class", "arrow"),
                    new XAttribute("transform", $"translate({Number(marker.X + markerWidth / 2.0 - 11)} {Number(marker.Y)}) rotate({Number(angle)})"),
                    new XAttribute("d", "M -5 0 H 4 M 0 -4 L 4 0 L 0 4"))));
        }

        return walk;
    }

    private static (string, string) SegmentKey(RouteStep step) =>
        string.CompareOrdinal(step.From, step.To) <= 0 ? (step.From, step.To) : (step.To, step.From);

    private static XElement BuildRetraceSummary(
        IReadOnlyList<Stroke> strokes, IReadOnlyDictionary<string, (int Count, double Cost)> retracing)
    {
        var summary = new XElement(Svg + "g",
            Box(716, 120, 252, 101 + 46.0 * strokes.Count, "card"),
            Label(736, 152, "section-title", "Retraced strokes"));
        if (strokes.Count == 0)
        {
            summary.Add(Label(736, 185, "muted", "No strokes repeated"));
            return summary;
        }

        summary.Add(Label(736, 178, "column", "Stroke"), Label(948, 178, "column right", "Extra cost"));
        for (var i = 0; i < strokes.Count; i++)
        {
            var stroke = strokes[i];
            var (count, cost) = retracing[stroke.Id];
            var y = 198 + 46.0 * i;
            summary.Add(new XElement(Svg + "g",
                new XElement(Svg + "title", $"{stroke.Id} · {stroke.From} – {stroke.To}"),
                Line(new Point(736, y - 9), new Point(948, y - 9), "divider"),
                Label(736, y + 11, "edge-name", Abbreviate(stroke.Id, 17)),
                Label(736, y + 28, "edge-detail", Abbreviate($"{stroke.From} – {stroke.To}", 23)),
                Label(948, y + 11, "cost right", $"+{DisplayCost(cost)}"),
                Label(948, y + 28, "edge-detail right", count == 1 ? "1 extra pass" : $"{count} extra passes")));
        }

        return summary;
    }

    private static Dictionary<string, Point> ProjectVertices(IReadOnlyList<Vertex> vertices)
    {
        var minX = vertices.Min(vertex => vertex.X);
        var minY = vertices.Min(vertex => vertex.Y);
        var maxX = vertices.Max(vertex => vertex.X);
        var maxY = vertices.Max(vertex => vertex.Y);
        // Halve extreme coordinates before taking their difference to keep the span finite.
        var factor = double.IsFinite(maxX - minX) && double.IsFinite(maxY - minY) ? 1.0 : 0.5;
        var width = maxX * factor - minX * factor;
        var height = maxY * factor - minY * factor;
        var span = Math.Max(width, height);
        if (span == 0)
        {
            return vertices.ToDictionary(vertex => vertex.Id, _ => new Point(362, 385), StringComparer.Ordinal);
        }

        var scale = Math.Min(510 / (width / span), 326 / (height / span));
        return vertices.ToDictionary(vertex => vertex.Id, vertex => new Point(
            362 + ((vertex.X * factor - minX * factor) / span - width / span / 2) * scale,
            385 + ((vertex.Y * factor - minY * factor) / span - height / span / 2) * scale), StringComparer.Ordinal);
    }

    private static XElement Metric(double x, string title, double cost, string kind = "") =>
        new(Svg + "g",
            Label(x, 48, "muted", title),
            Label(x, 79, $"metric {kind}", DisplayCost(cost)));

    private static XElement Box(double x, double y, double width, double height, string kind, int radius = 12) =>
        new(Svg + "rect", new XAttribute("x", Number(x)), new XAttribute("y", Number(y)),
            new XAttribute("width", Number(width)), new XAttribute("height", Number(height)),
            new XAttribute("rx", radius), new XAttribute("class", kind));

    private static XElement Line(Point from, Point to, string kind) =>
        new(Svg + "line", new XAttribute("x1", Number(from.X)), new XAttribute("y1", Number(from.Y)),
            new XAttribute("x2", Number(to.X)), new XAttribute("y2", Number(to.Y)), new XAttribute("class", kind));

    private static XElement Dot(Point point, int radius, string kind, string? title = null) =>
        new(Svg + "circle", new XAttribute("cx", Number(point.X)), new XAttribute("cy", Number(point.Y)),
            new XAttribute("r", radius), new XAttribute("class", kind),
            title is null ? null : new XElement(Svg + "title", title));

    private static XElement Label(double x, double y, string kind, string contents) =>
        new(Svg + "text", new XAttribute("x", Number(x)), new XAttribute("y", Number(y)),
            new XAttribute("class", kind), contents);

    private static string Abbreviate(string text, int length)
    {
        if (text.Length <= length)
        {
            return text;
        }

        var end = char.IsHighSurrogate(text[length - 2]) ? length - 2 : length - 1;
        return text[..end] + "…";
    }

    private static string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static string DisplayCost(double value) => value.ToString("G8", CultureInfo.InvariantCulture);

    private readonly record struct Point(double X, double Y);

    private const string Styles = """
        svg { font-family: system-ui, 'Segoe UI', sans-serif; fill: #192e41; }
        .page { fill: #f2f5f7; }
        .card { fill: #fff; stroke: #dce4ea; }
        .drawing { fill: #f8fafb; }
        .title { font-size: 34px; font-weight: 730; letter-spacing: -.8px; }
        .muted { fill: #4a6276; font-size: 14px; }
        .metric { font-size: 26px; font-weight: 680; font-variant-numeric: tabular-nums; }
        .legend { fill: #41586c; font-size: 12px; font-weight: 550; }
        .stroke { stroke: #49647c; stroke-width: 3px; stroke-linecap: round; }
        .halo { stroke: #f7d9b9; stroke-width: 11px; stroke-linecap: round; }
        .retraced { stroke: #a94721; }
        .vertex { fill: #254158; stroke: #fff; stroke-width: 2px; }
        .start { fill: #176762; stroke: #fff; stroke-width: 2px; }
        .step { color: #234460; }
        .extra { color: #a03917; }
        .leader { stroke: currentColor; stroke-width: 1px; opacity: .65; }
        .badge { fill: #fff; stroke: currentColor; stroke-width: 1px; }
        .extra .badge { fill: #fff1e2; }
        .step-number { fill: currentColor; text-anchor: middle; font-size: 12px; font-weight: 700; }
        .arrow { fill: none; stroke: currentColor; stroke-width: 1.5px; stroke-linecap: round; stroke-linejoin: round; }
        .section-title { font-size: 17px; font-weight: 700; }
        .column { fill: #4a6276; font-size: 12px; font-weight: 650; }
        .divider { stroke: #e3eaf0; }
        .edge-name { font-size: 14px; font-weight: 650; }
        .edge-detail { fill: #4a6276; font-size: 11px; }
        .cost, .extra-number { fill: #a03917; }
        .cost { font-size: 14px; font-weight: 650; font-variant-numeric: tabular-nums; }
        .right { text-anchor: end; }
        """;
}
