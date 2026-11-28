namespace OneStrokeRoute;

public static class RouteSolver
{
    public static Route Solve(Drawing drawing)
    {
        ArgumentNullException.ThrowIfNull(drawing);

        if (drawing.Vertices is not { Count: > 0 } || drawing.Edges is not { Count: > 0 })
        {
            throw new ArgumentException("A drawing needs vertices and at least one edge.", nameof(drawing));
        }

        var vertices = drawing.Vertices.OrderBy(vertex => vertex?.Id, StringComparer.Ordinal).ToArray();
        var vertexIndices = new Dictionary<string, int>(StringComparer.Ordinal);
        var adjacency = new List<int>[vertices.Length];

        for (var index = 0; index < vertices.Length; index++)
        {
            var vertex = vertices[index];
            if (vertex is null || string.IsNullOrWhiteSpace(vertex.Id))
            {
                throw new ArgumentException("Every vertex needs an ID.", nameof(drawing));
            }

            if (!vertexIndices.TryAdd(vertex.Id, index))
            {
                throw new ArgumentException($"Vertex ID '{vertex.Id}' is duplicated.", nameof(drawing));
            }

            if (!double.IsFinite(vertex.X) || !double.IsFinite(vertex.Y))
            {
                throw new ArgumentException($"Vertex '{vertex.Id}' needs finite coordinates.", nameof(drawing));
            }

            adjacency[index] = [];
        }

        var edges = new List<Edge>(drawing.Edges.Count);
        var edgeIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var stroke in drawing.Edges.OrderBy(edge => edge?.Id, StringComparer.Ordinal))
        {
            if (stroke is null || string.IsNullOrWhiteSpace(stroke.Id))
            {
                throw new ArgumentException("Every edge needs an ID.", nameof(drawing));
            }

            if (!edgeIds.Add(stroke.Id))
            {
                throw new ArgumentException($"Edge ID '{stroke.Id}' is duplicated.", nameof(drawing));
            }

            if (stroke.From is null || stroke.To is null ||
                !vertexIndices.TryGetValue(stroke.From, out var from) ||
                !vertexIndices.TryGetValue(stroke.To, out var to) || from == to)
            {
                throw new ArgumentException($"Edge '{stroke.Id}' needs two distinct vertex IDs from the drawing.", nameof(drawing));
            }

            var cost = stroke.Cost ?? double.Hypot(vertices[from].X - vertices[to].X, vertices[from].Y - vertices[to].Y);
            if (!double.IsFinite(cost) || cost < 0)
            {
                throw new ArgumentException($"Edge '{stroke.Id}' needs a finite, nonnegative cost.", nameof(drawing));
            }

            AddEdge(new Edge(stroke.Id, from, to, cost), edges, adjacency);
        }

        if (!IsConnected(edges, adjacency))
        {
            throw new ArgumentException("The drawing must be connected.", nameof(drawing));
        }

        var oddVertices = Enumerable.Range(0, vertices.Length)
            .Where(vertex => adjacency[vertex].Count % 2 != 0)
            .ToArray();
        if (oddVertices.Length > 6)
        {
            throw new ArgumentException("The drawing can have at most six odd-degree vertices.", nameof(drawing));
        }

        var originalCost = edges.Sum(edge => edge.Cost);
        var retraceCost = 0.0;
        if (oddVertices.Length > 0)
        {
            var paths = oddVertices.Select(vertex => FindShortestPaths(vertex, edges, adjacency)).ToArray();
            foreach (var (source, target) in FindMinimumPairing(oddVertices, paths))
            {
                var vertex = oddVertices[target];
                while (vertex != oddVertices[source])
                {
                    var edge = edges[paths[source].Predecessors[vertex]];
                    AddEdge(edge, edges, adjacency);
                    retraceCost += edge.Cost;
                    vertex = edge.OtherEndpoint(vertex);
                }
            }
        }

        if (!double.IsFinite(originalCost + retraceCost))
        {
            throw new ArgumentException("The total route cost must fit in a finite number.", nameof(drawing));
        }

        return new Route(FindEulerCircuit(vertices, edges, adjacency), originalCost, retraceCost);
    }

    private static void AddEdge(Edge edge, List<Edge> edges, List<int>[] adjacency)
    {
        adjacency[edge.From].Add(edges.Count);
        adjacency[edge.To].Add(edges.Count);
        edges.Add(edge);
    }

    private static bool IsConnected(List<Edge> edges, List<int>[] adjacency)
    {
        var seen = new HashSet<int> { 0 };
        var pending = new Stack<int>();
        pending.Push(0);
        while (pending.TryPop(out var vertex))
        {
            foreach (var edgeIndex in adjacency[vertex])
            {
                var neighbor = edges[edgeIndex].OtherEndpoint(vertex);
                if (seen.Add(neighbor))
                {
                    pending.Push(neighbor);
                }
            }
        }

        return seen.Count == adjacency.Length;
    }

    private static ShortestPaths FindShortestPaths(int start, List<Edge> edges, List<int>[] adjacency)
    {
        var distances = new double[adjacency.Length];
        var predecessors = new int[adjacency.Length];
        Array.Fill(distances, double.PositiveInfinity);
        Array.Fill(predecessors, -1);
        distances[start] = 0;

        var queue = new PriorityQueue<int, (double Distance, int Vertex)>();
        queue.Enqueue(start, (0, start));
        while (queue.TryDequeue(out var vertex, out var priority))
        {
            if (priority.Distance != distances[vertex])
            {
                continue;
            }

            foreach (var edgeIndex in adjacency[vertex])
            {
                var edge = edges[edgeIndex];
                var neighbor = edge.OtherEndpoint(vertex);
                var distance = priority.Distance + edge.Cost;
                if (distance < distances[neighbor])
                {
                    distances[neighbor] = distance;
                    predecessors[neighbor] = edgeIndex;
                    queue.Enqueue(neighbor, (distance, neighbor));
                }
            }
        }

        return new ShortestPaths(distances, predecessors);
    }

    private static (int Source, int Target)[] FindMinimumPairing(int[] oddVertices, ShortestPaths[] paths)
    {
        var current = new (int Source, int Target)[oddVertices.Length / 2];
        var best = new (int Source, int Target)[current.Length];
        var bestCost = double.PositiveInfinity;

        Search(Enumerable.Range(0, oddVertices.Length).ToArray(), 0, 0);
        if (!double.IsFinite(bestCost))
        {
            throw new ArgumentException("The retracing cost must fit in a finite number.", "drawing");
        }

        return best;

        void Search(int[] remaining, int pairIndex, double cost)
        {
            if (remaining.Length == 0)
            {
                if (cost < bestCost)
                {
                    bestCost = cost;
                    current.CopyTo(best, 0);
                }

                return;
            }

            var source = remaining[0];
            foreach (var target in remaining.Skip(1))
            {
                current[pairIndex] = (source, target);
                var unpaired = remaining.Skip(1).Where(vertex => vertex != target).ToArray();
                Search(unpaired, pairIndex + 1, cost + paths[source].Distances[oddVertices[target]]);
            }
        }
    }

    private static RouteStep[] FindEulerCircuit(Vertex[] vertices, List<Edge> edges, List<int>[] adjacency)
    {
        var used = new bool[edges.Count];
        var nextIncident = new int[vertices.Length];
        var pending = new Stack<(int Vertex, int IncomingEdge)>();
        var reversed = new List<(int EdgeIndex, int To)>(edges.Count);
        pending.Push((0, -1));

        while (pending.TryPeek(out var frame))
        {
            var incident = adjacency[frame.Vertex];
            while (nextIncident[frame.Vertex] < incident.Count && used[incident[nextIncident[frame.Vertex]]])
            {
                nextIncident[frame.Vertex]++;
            }

            if (nextIncident[frame.Vertex] == incident.Count)
            {
                pending.Pop();
                if (frame.IncomingEdge >= 0)
                {
                    reversed.Add((frame.IncomingEdge, frame.Vertex));
                }

                continue;
            }

            var edgeIndex = incident[nextIncident[frame.Vertex]++];
            used[edgeIndex] = true;
            pending.Push((edges[edgeIndex].OtherEndpoint(frame.Vertex), edgeIndex));
        }

        reversed.Reverse();
        var seenStrokes = new HashSet<string>(StringComparer.Ordinal);
        var steps = new RouteStep[reversed.Count];
        for (var index = 0; index < reversed.Count; index++)
        {
            var (edgeIndex, to) = reversed[index];
            var edge = edges[edgeIndex];
            steps[index] = new RouteStep(
                edgeIndex + 1,
                edge.Id,
                vertices[edge.OtherEndpoint(to)].Id,
                vertices[to].Id,
                edge.Cost,
                !seenStrokes.Add(edge.Id));
        }

        return steps;
    }

    private readonly record struct Edge(string Id, int From, int To, double Cost)
    {
        public int OtherEndpoint(int vertex) => vertex == From ? To : From;
    }

    private readonly record struct ShortestPaths(double[] Distances, int[] Predecessors);
}
