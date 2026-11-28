namespace OneStrokeRoute;

public sealed record Vertex(string Id, double X, double Y);

public sealed record Stroke(string Id, string From, string To, double? Cost = null);

public sealed record Drawing(IReadOnlyList<Vertex> Vertices, IReadOnlyList<Stroke> Edges);

public sealed record RouteStep(int InstanceId, string EdgeId, string From, string To, double Cost, bool IsRetrace);

public sealed record Route(IReadOnlyList<RouteStep> Steps, double OriginalCost, double RetraceCost)
{
    public double TotalCost => OriginalCost + RetraceCost;
}
