# One Stroke Route

Turn a connected, weighted line drawing into a minimum-cost pen route that returns to its starting point. The generated SVG numbers each step, shows its direction, and highlights strokes the pen retraces.

## Run with .NET 10

```sh
dotnet run --project src/OneStrokeRoute -- samples/unit-square.json out/unit-square.svg
dotnet run --project src/OneStrokeRoute -- samples/square-diagonal.json out/square-diagonal.svg
dotnet run --project src/OneStrokeRoute -- samples/weighted-hexagon.json out/weighted-hexagon.svg
```

Open an output SVG in a browser. The CLI also prints the step count and the original, retracing, and total costs. It creates the output directory and replaces an existing output file after rendering succeeds.

| Drawing | Retraced strokes | Extra cost | Total cost |
| --- | --- | ---: | ---: |
| Unit square | None | 0 | 4 |
| Unit square with a diagonal | `AC` | √2 | 4 + 2√2 |
| Weighted hexagon with six spokes | `AB`, `CD`, `EH`, `FH` | 8 | 64 |

## Drawing format

Provide a JSON object with `vertices` and `edges` arrays. Each vertex has a unique `id` and finite `x` and `y` coordinates. Each undirected edge has a unique `id`, two distinct vertex IDs in `from` and `to`, and an optional nonnegative `cost`. Omit `cost` to use the straight-line distance. Parallel edges may share endpoints while keeping separate edge IDs.

The drawing must be connected and have at most six odd-degree vertices. Shared vertex IDs define joins. To make a crossing a junction, split the crossing edges at an explicit shared vertex.

## How it works

The solver finds shortest paths between the odd vertices with Dijkstra's algorithm, enumerates up to 15 complete pairings, and duplicates the paths in the cheapest pairing. Hierholzer's algorithm then walks every edge instance once in a closed circuit. This is the undirected Chinese postman algorithm. [Edmonds and Johnson](https://web.eecs.umich.edu/~pettie/matching/Edmonds-Johnson-chinese-postman.pdf)

The SVG's `walk` group contains one child per step, in traversal order. Its data attributes record the step number, original edge ID, instance ID, directed endpoints, cost, and whether the step retraces a stroke already visited.

## Verify

```sh
dotnet test
```

The tests read the exported SVG and check step order, continuity, closure, edge coverage, and the expected original and extra costs.
