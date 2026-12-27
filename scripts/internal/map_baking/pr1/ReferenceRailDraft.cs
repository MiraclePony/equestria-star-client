using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace EquestriaStar.Internal.MapBaking.Pr1;

/// <summary>
/// Hand-crafted papercraft railway generator for the static P9 board map:
///   - Unified undirected graph with smooth quadratic Bezier fillets (zero jagged corners)
///   - Welded junction switch plates at Y/T forks (zero cracked rail ends)
///   - Building-aware station routing (skirts station fronts & city perimeters cleanly, zero clipping)
///   - Grounded 3-layer track: sandy paper ballast bed + warm walnut sleepers + twin folded steel rails
///   - Real origami wooden trestle bridges with side parapets, posts, and grounded piers over all gaps
///   - Origami wooden buffer stops at dead-ends + cozy mini platforms on plain stations (D1/H4/I1)
///   - Exports smooth sampled world polylines in metadata ("train_routes_json") for runtime mini-train
/// </summary>
public static class ReferenceRailDraft
{
    public static bool QuietStyle = true;

    private sealed class Trace
    {
        public string[][] Routes { get; set; } = [];
    }

    private sealed class TrainRouteExport
    {
        public string[] Stations { get; set; } = [];
        public float[][] Points { get; set; } = [];
    }

    // Landmark cells that have dense 3D buildings so the track should skirt their open apron/perimeter
    // rather than cutting straight through the center spire or station walls.
    private static readonly HashSet<string> FrontApronStations = new(StringComparer.Ordinal)
    {
        "A15", // 小马谷火车站
        "F4",  // 中心城火车站
        "E8",  // 马哈顿火车站
    };

    private static readonly HashSet<string> PlainMiniStations = new(StringComparer.Ordinal)
    {
        "D1",
        "H4",
        "I1",
    };

    public static void Add(Node3D parent, IReadOnlyDictionary<string, HexCell3D> cells)
    {
        var trace = JsonSerializer.Deserialize<Trace>(
            FileAccess.GetFileAsString("res://assets/internal/map_baking/pr1/reference-rail-draft.json"),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

        var root = new Node3D { Name = "ReferenceRailDraft" };
        root.SetMeta("art_status", "image_trace_station_ports_not_verified");
        parent.AddChild(root);

        var radius = cells.Values.First().Radius;
        var fairy = QuietStyle && ArtRenderProfile.IsFairy;

        // ── 1. Build clean undirected graph of all railway cell connections ──
        var adjacency = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var uniqueEdges = new List<(string A, string B)>();
        var edgeSet = new HashSet<string>(StringComparer.Ordinal);

        void EnsureNode(string code)
        {
            if (!adjacency.ContainsKey(code)) adjacency[code] = [];
        }

        foreach (var route in trace.Routes)
        {
            for (var i = 0; i < route.Length - 1; i++)
            {
                var u = route[i];
                var v = route[i + 1];
                if (!cells.ContainsKey(u) || !cells.ContainsKey(v) || u == v) continue;
                var key = string.CompareOrdinal(u, v) < 0 ? $"{u}:{v}" : $"{v}:{u}";
                if (!edgeSet.Add(key)) continue;
                EnsureNode(u);
                EnsureNode(v);
                adjacency[u].Add(v);
                adjacency[v].Add(u);
                uniqueEdges.Add((u, v));
            }
        }

        // ── 2. Compute collision-free anchor position for every cell on the railway ──
        var anchors = new Dictionary<string, Vector3>(StringComparer.Ordinal);
        foreach (var code in adjacency.Keys)
        {
            var cell = cells[code];
            anchors[code] = ComputeCleanRailAnchor(code, cell, adjacency[code], cells, radius);
        }

        // ── 3. Build smooth curved polylines for every connected chain & junction ──
        // Strategy: decompose the graph into maximal paths between "key nodes" (degree != 2),
        // then apply smooth quadratic Bezier fillets at every internal bend (degree 2) and
        // gentle building-avoidance shoulder waypoints where a line enters a landmark station.
        var keyNodes = adjacency.Where(kv => kv.Value.Count != 2).Select(kv => kv.Key)
            .ToHashSet(StringComparer.Ordinal);

        var visitedEdges = new HashSet<string>(StringComparer.Ordinal);
        var chains = new List<List<string>>();

        string EdgeKey(string a, string b) => string.CompareOrdinal(a, b) < 0 ? $"{a}:{b}" : $"{b}:{a}";

        foreach (var start in keyNodes.OrderBy(k => k, StringComparer.Ordinal))
        {
            foreach (var next in adjacency[start].OrderBy(k => k, StringComparer.Ordinal))
            {
                if (!visitedEdges.Add(EdgeKey(start, next))) continue;
                var chain = new List<string> { start, next };
                var prev = start;
                var cur = next;
                while (!keyNodes.Contains(cur))
                {
                    var nxt = adjacency[cur].FirstOrDefault(n => n != prev);
                    if (nxt == null) break;
                    visitedEdges.Add(EdgeKey(cur, nxt));
                    chain.Add(nxt);
                    prev = cur;
                    cur = nxt;
                }
                chains.Add(chain);
            }
        }

        // Also handle any closed cycle of degree-2 nodes if one ever exists
        foreach (var (u, v) in uniqueEdges)
        {
            if (!visitedEdges.Add(EdgeKey(u, v))) continue;
            var chain = new List<string> { u, v };
            var prev = u;
            var cur = v;
            while (true)
            {
                var nxt = adjacency[cur].FirstOrDefault(n => n != prev);
                if (nxt == null || nxt == u) { if (nxt == u) chain.Add(u); break; }
                visitedEdges.Add(EdgeKey(cur, nxt));
                chain.Add(nxt);
                prev = cur;
                cur = nxt;
            }
            chains.Add(chain);
        }

        // Sample every chain into a silky smooth world-space polyline!
        var sampledChains = new List<List<Vector3>>();
        var edgePolylines = new Dictionary<string, List<Vector3>>(StringComparer.Ordinal);
        var chainCodeLists = new List<List<string>>();

        foreach (var chain in chains)
        {
            var rawPts = BuildControlPointsForChain(chain, anchors, cells, radius);
            var smooth = SmoothPolylineWithFillets(rawPts, radius);
            if (smooth.Count < 2) continue;
            sampledChains.Add(smooth);
            chainCodeLists.Add(chain);

            // Also store per-chain lookup for scenic train route export
            var cKey = $"{chain[0]}->{chain[^1]}";
            edgePolylines[cKey] = smooth;
            var rev = new List<Vector3>(smooth);
            rev.Reverse();
            edgePolylines[$"{chain[^1]}->{chain[0]}"] = rev;
        }

        // ── 4. Prepare tactile papercraft materials & SurfaceTools ──
        var ballastMat = OrigamiMapPresentation.PaperMaterial(new Color(fairy ? "cfc5af" : "c9bfa8"));
        var tieMat = OrigamiMapPresentation.PaperMaterial(new Color("7d5e45"));
        var railMat = OrigamiMapPresentation.PaperMaterial(new Color(fairy ? "d4cec2" : "c8c2b6"));
        var bridgeDeckMat = OrigamiMapPresentation.PaperMaterial(new Color("9c7856"));
        var bridgeRailMat = OrigamiMapPresentation.PaperMaterial(new Color("b5906a"));
        var bridgePierMat = OrigamiMapPresentation.PaperMaterial(new Color("77583e"));
        var accentRedMat = OrigamiMapPresentation.PaperMaterial(new Color("c95c4e"));
        var signCreamMat = OrigamiMapPresentation.PaperMaterial(new Color("efe5cd"));

        var ballastSt = BeginTool(ballastMat);
        var ballastCapsSt = BeginTool(ballastMat);
        var tieSt = BeginTool(tieMat);
        var railSt = BeginTool(railMat);
        var bridgeDeckSt = BeginTool(bridgeDeckMat);
        var bridgeDeckBoxesSt = BeginTool(bridgeDeckMat);
        var bridgeRailSt = BeginTool(bridgeRailMat);
        var bridgeRailPostsSt = BeginTool(bridgeRailMat);
        var bridgePierSt = BeginTool(bridgePierMat);
        var accentSt = BeginTool(accentRedMat);
        var signSt = BeginTool(signCreamMat);

        var hexPoly = Enumerable.Range(0, 6)
            .Select(k => new Vector2(Mathf.Cos(Mathf.DegToRad(30 + k * 60)), Mathf.Sin(Mathf.DegToRad(30 + k * 60))) * (radius * 1.015f))
            .ToArray();

        bool OnHex(Vector3 p)
        {
            foreach (var c in cells.Values)
            {
                var dx = p.X - c.Position.X;
                var dz = p.Z - c.Position.Z;
                if (dx * dx + dz * dz > radius * radius * 1.15f) continue;
                if (Geometry2D.IsPointInPolygon(new Vector2(dx, dz), hexPoly)) return true;
            }
            return false;
        }

        var centerlines = new List<Vector3>();
        var clearancePoints = new List<Vector3>();
        var bridgeSpanCount = 0;

        // Track profile heights (cleanly grounded on hex top Y=0, ZERO floating!)
        var ballastHalfTop = radius * 0.105f;
        var ballastHalfBot = radius * 0.135f;
        var ballastY0 = radius * 0.002f;
        var ballastY1 = radius * 0.015f;

        var tieBox = new BoxMesh { Size = new Vector3(radius * 0.215f, radius * 0.014f, radius * 0.044f) };
        var tieY = radius * 0.018f;
        var tieSpacing = radius * 0.165f;

        var railGauge = radius * 0.056f;
        var railHalfW = radius * 0.012f;
        var railY0 = radius * 0.023f;
        var railY1 = radius * 0.039f;

        // ── 5. Sweep every smooth curved chain into ballast, sleepers, twin rails & trestle bridges ──
        foreach (var poly in sampledChains)
        {
            // Resample uniformly at fine step so bridges, sleepers & rails have silky precision
            var dense = ResamplePolyline(poly, radius * 0.065f);
            if (dense.Count < 2) continue;

            for (var i = 0; i < dense.Count - 1; i++)
            {
                centerlines.Add(dense[i]);
                centerlines.Add(dense[i + 1]);
            }

            // Continuous ballast bed strip (sits right on hex tops & bridge decks)
            ExtrudeTrapezoidStrip(ballastSt, dense, ballastHalfBot, ballastHalfTop, ballastY0, ballastY1);

            // Continuous left & right twin rails (smooth parallel frames, ZERO miter cracks!)
            foreach (var side in new[] { -1f, 1f })
            {
                var railPts = OffsetPolylineLateral(dense, side * railGauge);
                ExtrudeTrapezoidStrip(railSt, railPts, railHalfW * 1.12f, railHalfW, railY0, railY1);
            }

            // Evenly spaced warm walnut wooden sleepers strictly perpendicular to curve tangent
            var sleeperSamples = ResamplePolylineWithTangents(dense, tieSpacing);
            foreach (var (pos, dir) in sleeperSamples)
            {
                var p = new Vector3(pos.X, tieY, pos.Z);
                var basis = new Basis(Vector3.Up, Mathf.Atan2(dir.X, dir.Z));
                tieSt.AppendFrom(tieBox, 0, new Transform3D(basis, p));
                clearancePoints.Add(p);
            }

            // Detect contiguous gap spans outside hex tiles -> build full Origami Wooden Trestle Bridges!
            var onFlags = dense.Select(OnHex).ToArray();
            int? runStart = null;
            for (var i = 0; i <= dense.Count; i++)
            {
                var isGap = i < dense.Count && !onFlags[i];
                if (isGap && runStart == null) runStart = i;
                if (!isGap && runStart != null)
                {
                    var sIdx = Math.Max(0, runStart.Value - 2);
                    var eIdx = Math.Min(dense.Count - 1, i + 1);
                    var spanPts = dense.GetRange(sIdx, eIdx - sIdx + 1);
                    if (spanPts.Count >= 2)
                    {
                        AddOrigamiTrestleBridge(spanPts, radius, bridgeDeckSt, bridgeRailSt, bridgeRailPostsSt, bridgePierSt);
                        bridgeSpanCount++;
                    }
                    runStart = null;
                }
            }
        }

        // ── 6. Welded Junction Timber Switch Plates (Degree >= 3 hubs!) ──
        var junctionCount = 0;
        foreach (var (code, neighbors) in adjacency)
        {
            if (neighbors.Count < 3) continue;
            var hub = anchors[code];
            var plateCyl = new CylinderMesh
            {
                TopRadius = radius * 0.165f,
                BottomRadius = radius * 0.195f,
                Height = radius * 0.017f,
                RadialSegments = 8,
            };
            ballastCapsSt.AppendFrom(plateCyl, 0, new Transform3D(Basis.Identity, new Vector3(hub.X, radius * 0.0085f, hub.Z)));

            var frogCyl = new CylinderMesh
            {
                TopRadius = radius * 0.095f,
                BottomRadius = radius * 0.105f,
                Height = radius * 0.010f,
                RadialSegments = 8,
            };
            tieSt.AppendFrom(frogCyl, 0, new Transform3D(Basis.Identity, new Vector3(hub.X, radius * 0.020f, hub.Z)));
            junctionCount++;
        }

        // ── 7. Terminal Wooden Buffer Stops (Degree == 1 dead-ends!) ──
        foreach (var (code, neighbors) in adjacency)
        {
            if (neighbors.Count != 1) continue;
            var endPos = anchors[code];
            var fromPos = anchors[neighbors[0]];
            var dir = (endPos - fromPos);
            dir.Y = 0;
            dir = dir.LengthSquared() > 1e-5f ? dir.Normalized() : Vector3.Forward;
            AddBufferStop(endPos, dir, radius, bridgePierSt, accentSt, signSt);
        }

        // ── 8. Cozy Mini Origami Station Platforms on Plain Stations (D1 / H4 / I1) ──
        foreach (var code in PlainMiniStations)
        {
            if (!anchors.TryGetValue(code, out var hub) || !adjacency.TryGetValue(code, out var neighbors) || neighbors.Count == 0)
                continue;
            var dir = (anchors[neighbors[0]] - hub);
            dir.Y = 0;
            dir = dir.LengthSquared() > 1e-5f ? dir.Normalized() : Vector3.Forward;
            // Pick lateral side pointing toward center of hex so platform always stays inside hex!
            var lat = new Vector3(-dir.Z, 0, dir.X);
            var toCenter = cells[code].GlobalPosition - hub;
            if (lat.Dot(toCenter) < 0) lat = -lat;
            var platCenter = hub + lat * (radius * 0.25f);
            AddMiniStationPlatform(platCenter, dir, lat, radius, bridgeDeckBoxesSt, bridgePierSt, accentSt, signSt);
            clearancePoints.Add(platCenter);
        }

        // ── 9. Commit clean static meshes (never mix AddVertex & AppendFrom in same SurfaceTool!) ──
        AddMesh(root, "PaperBallastBed", ballastSt, GeometryInstance3D.ShadowCastingSetting.Off);
        AddMesh(root, "JunctionBallastPlates", ballastCapsSt, GeometryInstance3D.ShadowCastingSetting.Off);
        AddMesh(root, "PaperSleepers", tieSt, GeometryInstance3D.ShadowCastingSetting.On);
        AddMesh(root, "CreamDoubleRails", railSt, GeometryInstance3D.ShadowCastingSetting.On);
        if (bridgeSpanCount > 0)
        {
            AddMesh(root, "TrestleBridgeDecks", bridgeDeckSt, GeometryInstance3D.ShadowCastingSetting.On);
            AddMesh(root, "TrestleBridgeRailings", bridgeRailSt, GeometryInstance3D.ShadowCastingSetting.On);
            AddMesh(root, "TrestleBridgePosts", bridgeRailPostsSt, GeometryInstance3D.ShadowCastingSetting.On);
        }
        AddMesh(root, "MiniStationDecks", bridgeDeckBoxesSt, GeometryInstance3D.ShadowCastingSetting.On);
        AddMesh(root, "TrestlePiersAndBuffers", bridgePierSt, GeometryInstance3D.ShadowCastingSetting.On);
        AddMesh(root, "StationAccents", accentSt, GeometryInstance3D.ShadowCastingSetting.On);
        AddMesh(root, "StationSigns", signSt, GeometryInstance3D.ShadowCastingSetting.On);

        // ── 10. Export metadata (preserve existing contract + add smooth scenic train loops!) ──
        root.SetMeta("centerline_segments", centerlines.ToArray());
        root.SetMeta("bridge_deck_spans", bridgeSpanCount);
        root.SetMeta("junction_count", junctionCount);
        root.SetMeta("rail_gauge_diameter_ratio", 0.056f);
        root.SetMeta("rail_width_diameter_ratio", 0.012f);
        root.SetMeta("reserved_points", clearancePoints.ToArray());

        var trainExports = BuildScenicTrainRoutes(trace.Routes, anchors, cells, radius);
        root.SetMeta("train_routes_json", JsonSerializer.Serialize(trainExports));

        // ── 11. Prune or gently nudge conflicting small vegetation/crystals off the curved tracks ──
        ClearObstaclesAlongTracks(cells, clearancePoints, radius);

        ConceptPaperStyle.Apply(root);
    }

    private static Vector3 ComputeCleanRailAnchor(
        string code,
        HexCell3D cell,
        List<string> neighbors,
        IReadOnlyDictionary<string, HexCell3D> cells,
        float radius)
    {
        var center = cell.GlobalPosition;
        center.Y = 0f;

        // 1. Dedicated Train Stations (A15, F4, E8): anchor cleanly on the open front platform apron!
        if (FrontApronStations.Contains(code))
        {
            var visual = cell.GetNodeOrNull<Node3D>("VisualRoot/CustomVisualRoot/OrigamiAsset");
            if (visual != null)
            {
                var forward = visual.GlobalBasis * Vector3.Back;
                forward.Y = 0;
                if (forward.LengthSquared() > 1e-4f)
                {
                    forward = forward.Normalized();
                    var apronDist = code switch
                    {
                        "A15" => 0.68f, // cleanly in front of Ponyville Station's wooden steps
                        "F4" => 0.74f,  // cleanly in front of Canterlot Station's marble steps & planters
                        "E8" => 0.68f,  // cleanly along Manehattan Station's wide street plaza
                        _ => 0.62f,
                    };
                    var p = center + forward * (radius * apronDist);
                    p.Y = 0f;
                    return p;
                }
            }
        }

        // 2. Named Landmark City Hubs (C10 Crystal Empire, C1, L8, K9, J4, G5):
        //    Pull rail hub cleanly to the clear front/outer apron outside the central landmark tower!
        var art = cell.Data != null ? OrigamiArtCatalog.Resolve(cell.Data) : null;
        if (art != null && art.Id != "everfree")
        {
            // Special custom safe apron for C10 (Crystal Empire): south-west / front open plaza rim
            // between C12 and C11 so rails NEVER stab the central Crystal Spire or cottages!
            if (code == "C10")
            {
                // Average direction toward C12 & C11 (south side of C10 hex, right at open margin!)
                var dir = Vector3.Zero;
                foreach (var n in new[] { "C12", "C11" })
                {
                    if (cells.TryGetValue(n, out var nc))
                        dir += (nc.GlobalPosition - center).Normalized();
                }
                dir.Y = 0;
                if (dir.LengthSquared() > 1e-4f)
                {
                    var p = center + dir.Normalized() * (radius * 0.72f);
                    p.Y = 0f;
                    return p;
                }
            }

            // General landmark station: pick the average direction toward its rail neighbors
            // (or front apron) at 0.58*radius so track meets the city edge cleanly without impaling buildings!
            var avgDir = Vector3.Zero;
            foreach (var n in neighbors)
            {
                var d = cells[n].GlobalPosition - center;
                d.Y = 0;
                if (d.LengthSquared() > 1e-4f) avgDir += d.Normalized();
            }

            var visual = cell.GetNodeOrNull<Node3D>("VisualRoot/CustomVisualRoot/OrigamiAsset");
            if (visual != null)
            {
                var forward = visual.GlobalBasis * Vector3.Back;
                forward.Y = 0;
                if (forward.LengthSquared() > 1e-4f)
                    avgDir += forward.Normalized() * 0.85f;
            }

            if (avgDir.LengthSquared() > 1e-4f)
            {
                var p = center + avgDir.Normalized() * (radius * 0.58f);
                p.Y = 0f;
                return p;
            }
        }

        // 3. Plain / Forest intermediate cells & plain mini-stations (D1, H4, I1):
        //    Exact hex center -> cleanest possible alignment, zero edge-grazing!
        return center;
    }

    /// <summary>
    /// Insert gentle shoulder waypoints when exiting a building station toward a neighbor behind/beside
    /// the building, so tracks curve gracefully AROUND the building instead of slicing through its roof!
    /// </summary>
    private static List<Vector3> BuildControlPointsForChain(
        List<string> chain,
        Dictionary<string, Vector3> anchors,
        IReadOnlyDictionary<string, HexCell3D> cells,
        float radius)
    {
        var pts = new List<Vector3>();
        for (var i = 0; i < chain.Count; i++)
        {
            var code = chain[i];
            var cur = anchors[code];

            // If approaching a building station from the previous cell, add a clean shoulder point
            // if the straight segment would pass close to the station's building center!
            if (i > 0 && IsBuildingStation(code, cells))
            {
                var prev = anchors[chain[i - 1]];
                if (TryGetAvoidanceShoulder(prev, cur, cells[code], radius, out var shoulder))
                    pts.Add(shoulder);
            }

            pts.Add(cur);

            // If departing a building station toward the next cell, check the exit segment too!
            if (i < chain.Count - 1 && IsBuildingStation(code, cells))
            {
                var next = anchors[chain[i + 1]];
                if (TryGetAvoidanceShoulder(cur, next, cells[code], radius, out var shoulder))
                    pts.Add(shoulder);
            }
        }
        return pts;
    }

    private static bool IsBuildingStation(string code, IReadOnlyDictionary<string, HexCell3D> cells)
    {
        // E8 Manehattan Station already anchors on its wide street plaza facing E9/E5
        if (code == "E8") return false;
        if (FrontApronStations.Contains(code)) return true;
        var data = cells[code].Data;
        var art = data != null ? OrigamiArtCatalog.Resolve(data) : null;
        return art != null && art.Id != "everfree";
    }

    private static bool TryGetAvoidanceShoulder(
        Vector3 a,
        Vector3 b,
        HexCell3D stationCell,
        float radius,
        out Vector3 shoulder)
    {
        shoulder = Vector3.Zero;
        var center = stationCell.GlobalPosition;
        center.Y = 0f;

        // Check closest distance from segment [a, b] to the landmark building center
        var ab = b - a;
        ab.Y = 0f;
        var lenSq = ab.LengthSquared();
        if (lenSq < 1e-4f) return false;
        var t = Mathf.Clamp((center - a).Dot(ab) / lenSq, 0.05f, 0.95f);
        var closest = a + ab * t;
        var offset = closest - center;
        offset.Y = 0f;

        // Safe clearance radius around a landmark building center
        var safeR = radius * 0.45f;
        if (offset.Length() >= safeR) return false;

        // Push the shoulder point cleanly around the outside of the building along the closer side!
        var perp = new Vector3(-ab.Z, 0f, ab.X).Normalized();
        var visual = stationCell.GetNodeOrNull<Node3D>("VisualRoot/CustomVisualRoot/OrigamiAsset");
        var prefer = offset.LengthSquared() > 1e-5f
            ? offset.Normalized()
            : (visual != null ? (visual.GlobalBasis * Vector3.Back) : perp);
        prefer.Y = 0f;
        if (prefer.LengthSquared() < 1e-5f) prefer = perp;
        var pushDir = perp.Dot(prefer) >= 0f ? perp : -perp;

        shoulder = center + pushDir * (radius * 0.72f);
        shoulder.Y = 0f;
        return true;
    }

    private static List<Vector3> SmoothPolylineWithFillets(List<Vector3> pts, float radius)
    {
        if (pts.Count <= 2) return [.. pts];
        var result = new List<Vector3> { pts[0] };
        const int arcSteps = 10;

        for (var i = 1; i < pts.Count - 1; i++)
        {
            var prev = pts[i - 1];
            var cur = pts[i];
            var next = pts[i + 1];

            var vIn = cur - prev;
            var vOut = next - cur;
            vIn.Y = 0f;
            vOut.Y = 0f;
            var lenIn = vIn.Length();
            var lenOut = vOut.Length();
            if (lenIn < 1e-4f || lenOut < 1e-4f) continue;

            var dIn = vIn / lenIn;
            var dOut = vOut / lenOut;
            var dot = Mathf.Clamp(dIn.Dot(dOut), -1f, 1f);

            // Nearly collinear -> keep simple point
            if (dot > 0.992f)
            {
                result.Add(cur);
                continue;
            }

            var fillet = Math.Min(Math.Min(lenIn * 0.44f, lenOut * 0.44f), radius * 0.62f);
            var pStart = cur - dIn * fillet;
            var pEnd = cur + dOut * fillet;

            for (var s = 0; s <= arcSteps; s++)
            {
                var u = s / (float)arcSteps;
                var inv = 1f - u;
                var q = inv * inv * pStart + 2f * inv * u * cur + u * u * pEnd;
                q.Y = 0f;
                if (result.Count == 0 || result[^1].DistanceSquaredTo(q) > 1e-6f)
                    result.Add(q);
            }
        }

        if (result[^1].DistanceSquaredTo(pts[^1]) > 1e-6f)
            result.Add(pts[^1]);
        return result;
    }

    private static List<Vector3> ResamplePolyline(List<Vector3> pts, float step)
    {
        var outPts = new List<Vector3> { pts[0] };
        var accum = 0f;
        for (var i = 0; i < pts.Count - 1; i++)
        {
            var a = pts[i];
            var b = pts[i + 1];
            var segLen = a.DistanceTo(b);
            if (segLen < 1e-5f) continue;
            var dist = step - accum;
            while (dist <= segLen)
            {
                outPts.Add(a.Lerp(b, dist / segLen));
                dist += step;
            }
            accum = segLen - (dist - step);
        }
        if (outPts[^1].DistanceSquaredTo(pts[^1]) > 1e-6f)
            outPts.Add(pts[^1]);
        return outPts;
    }

    private static List<(Vector3 Pos, Vector3 Dir)> ResamplePolylineWithTangents(List<Vector3> pts, float spacing)
    {
        var res = new List<(Vector3, Vector3)>();
        var total = 0f;
        for (var i = 0; i < pts.Count - 1; i++) total += pts[i].DistanceTo(pts[i + 1]);
        if (total < 1e-4f) return res;

        var count = Math.Max(1, (int)Math.Round(total / spacing));
        var actualStep = total / count;
        var nextD = actualStep * 0.5f;
        var walked = 0f;

        for (var i = 0; i < pts.Count - 1; i++)
        {
            var a = pts[i];
            var b = pts[i + 1];
            var segLen = a.DistanceTo(b);
            if (segLen < 1e-5f) continue;
            var dir = (b - a) / segLen;
            while (nextD <= walked + segLen + 1e-5f)
            {
                var t = Mathf.Clamp((nextD - walked) / segLen, 0f, 1f);
                res.Add((a.Lerp(b, t), dir));
                nextD += actualStep;
            }
            walked += segLen;
        }
        return res;
    }

    private static Vector3 TangentAt(List<Vector3> pts, int i)
    {
        Vector3 d;
        if (i == 0) d = pts[1] - pts[0];
        else if (i == pts.Count - 1) d = pts[^1] - pts[^2];
        else d = (pts[i + 1] - pts[i]).Normalized() + (pts[i] - pts[i - 1]).Normalized();
        d.Y = 0f;
        return d.LengthSquared() > 1e-6f ? d.Normalized() : Vector3.Forward;
    }

    private static List<Vector3> OffsetPolylineLateral(List<Vector3> pts, float offset)
    {
        var res = new List<Vector3>(pts.Count);
        for (var i = 0; i < pts.Count; i++)
        {
            var t = TangentAt(pts, i);
            var lat = new Vector3(-t.Z, 0f, t.X);
            res.Add(pts[i] + lat * offset);
        }
        return res;
    }

    private static void ExtrudeTrapezoidStrip(
        SurfaceTool st,
        List<Vector3> pts,
        float halfWBot,
        float halfWTop,
        float yBot,
        float yTop)
    {
        if (pts.Count < 2) return;
        for (var i = 0; i < pts.Count - 1; i++)
        {
            var t0 = TangentAt(pts, i);
            var t1 = TangentAt(pts, i + 1);
            var l0 = new Vector3(-t0.Z, 0f, t0.X);
            var l1 = new Vector3(-t1.Z, 0f, t1.X);

            var p0 = pts[i];
            var p1 = pts[i + 1];

            var tl0 = new Vector3(p0.X - l0.X * halfWTop, yTop, p0.Z - l0.Z * halfWTop);
            var tr0 = new Vector3(p0.X + l0.X * halfWTop, yTop, p0.Z + l0.Z * halfWTop);
            var tl1 = new Vector3(p1.X - l1.X * halfWTop, yTop, p1.Z - l1.Z * halfWTop);
            var tr1 = new Vector3(p1.X + l1.X * halfWTop, yTop, p1.Z + l1.Z * halfWTop);

            var bl0 = new Vector3(p0.X - l0.X * halfWBot, yBot, p0.Z - l0.Z * halfWBot);
            var br0 = new Vector3(p0.X + l0.X * halfWBot, yBot, p0.Z + l0.Z * halfWBot);
            var bl1 = new Vector3(p1.X - l1.X * halfWBot, yBot, p1.Z - l1.Z * halfWBot);
            var br1 = new Vector3(p1.X + l1.X * halfWBot, yBot, p1.Z + l1.Z * halfWBot);

            // Top face
            AddQuadOutward(st, tl0, tr0, tr1, tl1, Vector3.Up);
            // Left bevel side
            var nL = (-l0 - l1).Normalized() + Vector3.Up * 0.25f;
            AddQuadOutward(st, bl0, tl0, tl1, bl1, nL.Normalized());
            // Right bevel side
            var nR = (l0 + l1).Normalized() + Vector3.Up * 0.25f;
            AddQuadOutward(st, tr0, br0, br1, tr1, nR.Normalized());

            // End caps on first and last segment
            if (i == 0)
                AddQuadOutward(st, bl0, br0, tr0, tl0, -t0);
            if (i == pts.Count - 2)
                AddQuadOutward(st, br1, bl1, tl1, tr1, t1);
        }
    }

    private static void AddOrigamiTrestleBridge(
        List<Vector3> spanPts,
        float radius,
        SurfaceTool deckSt,
        SurfaceTool railSt,
        SurfaceTool postSt,
        SurfaceTool pierSt)
    {
        // 1. Thick curved warm-oak wooden bridge deck
        ExtrudeTrapezoidStrip(deckSt, spanPts, radius * 0.175f, radius * 0.165f, -radius * 0.062f, radius * 0.004f);

        // 2. Curved wooden side railings & bottom stringer beams along both edges
        foreach (var side in new[] { -1f, 1f })
        {
            var edgePts = OffsetPolylineLateral(spanPts, side * radius * 0.152f);
            // Top handrail beam
            ExtrudeTrapezoidStrip(railSt, edgePts, radius * 0.013f, radius * 0.013f, radius * 0.068f, radius * 0.088f);
            // Mid safety rail
            ExtrudeTrapezoidStrip(railSt, edgePts, radius * 0.010f, radius * 0.010f, radius * 0.036f, radius * 0.050f);
        }

        // 3. Vertical wooden railing posts along both sides
        var postBox = new BoxMesh { Size = new Vector3(radius * 0.024f, radius * 0.095f, radius * 0.024f) };
        var posts = ResamplePolylineWithTangents(spanPts, radius * 0.24f);
        foreach (var (pos, dir) in posts)
        {
            var lat = new Vector3(-dir.Z, 0f, dir.X);
            var basis = new Basis(Vector3.Up, Mathf.Atan2(dir.X, dir.Z));
            foreach (var side in new[] { -1f, 1f })
            {
                var p = pos + lat * (side * radius * 0.152f) + Vector3.Up * (radius * 0.044f);
                postSt.AppendFrom(postBox, 0, new Transform3D(basis, p));
            }
        }

        // 4. Sturdy grounded wooden A-frame trestle piers reaching cleanly down into meadow/water!
        var spanLen = 0f;
        for (var i = 0; i < spanPts.Count - 1; i++) spanLen += spanPts[i].DistanceTo(spanPts[i + 1]);
        var pierSpacing = Math.Max(radius * 0.52f, spanLen / Math.Max(1, (int)Math.Ceiling(spanLen / (radius * 0.62f))));
        var pierSamples = ResamplePolylineWithTangents(spanPts, pierSpacing);
        var pierH = radius * 0.34f;
        var legBox = new BoxMesh { Size = new Vector3(radius * 0.042f, pierH, radius * 0.046f) };
        var capBeam = new BoxMesh { Size = new Vector3(radius * 0.34f, radius * 0.036f, radius * 0.056f) };

        foreach (var (pos, dir) in pierSamples)
        {
            var lat = new Vector3(-dir.Z, 0f, dir.X);
            var yaw = Mathf.Atan2(dir.X, dir.Z);
            var basis = new Basis(Vector3.Up, yaw);
            // Crossbeam directly under deck
            pierSt.AppendFrom(capBeam, 0, new Transform3D(basis, new Vector3(pos.X, -radius * 0.072f, pos.Z)));
            // Twin slightly splayed timber legs anchored solidly below ground
            foreach (var side in new[] { -1f, 1f })
            {
                var legBasis = basis * new Basis(Vector3.Forward, side * Mathf.DegToRad(8f));
                var lp = pos + lat * (side * radius * 0.115f) + Vector3.Down * (radius * 0.065f + pierH * 0.5f);
                pierSt.AppendFrom(legBox, 0, new Transform3D(legBasis, lp));
            }
        }
    }

    private static void AddBufferStop(
        Vector3 pos,
        Vector3 dir,
        float radius,
        SurfaceTool woodSt,
        SurfaceTool redSt,
        SurfaceTool creamSt)
    {
        var lat = new Vector3(-dir.Z, 0f, dir.X);
        var basis = new Basis(Vector3.Up, Mathf.Atan2(dir.X, dir.Z));
        var post = new BoxMesh { Size = new Vector3(radius * 0.028f, radius * 0.115f, radius * 0.030f) };
        foreach (var side in new[] { -1f, 1f })
        {
            var p = pos + lat * (side * radius * 0.064f) + Vector3.Up * (radius * 0.058f);
            var tilt = basis * new Basis(Vector3.Right, Mathf.DegToRad(-14f));
            woodSt.AppendFrom(post, 0, new Transform3D(tilt, p));
        }
        // Iconic red-and-cream wooden stop beam across rails!
        var beam = new BoxMesh { Size = new Vector3(radius * 0.195f, radius * 0.038f, radius * 0.028f) };
        redSt.AppendFrom(beam, 0, new Transform3D(basis, pos + Vector3.Up * (radius * 0.088f)));
        var stripe = new BoxMesh { Size = new Vector3(radius * 0.065f, radius * 0.040f, radius * 0.031f) };
        creamSt.AppendFrom(stripe, 0, new Transform3D(basis, pos + Vector3.Up * (radius * 0.088f)));
    }

    private static void AddMiniStationPlatform(
        Vector3 center,
        Vector3 along,
        Vector3 outward,
        float radius,
        SurfaceTool deckSt,
        SurfaceTool woodSt,
        SurfaceTool redSt,
        SurfaceTool creamSt)
    {
        var basis = new Basis(Vector3.Up, Mathf.Atan2(along.X, along.Z));
        // Cozy wooden boarding platform beside the track
        var plat = new BoxMesh { Size = new Vector3(radius * 0.22f, radius * 0.042f, radius * 0.42f) };
        deckSt.AppendFrom(plat, 0, new Transform3D(basis, new Vector3(center.X, radius * 0.021f, center.Z)));

        // Two wooden canopy posts + cute pitched red/cream origami shelter roof!
        var post = new BoxMesh { Size = new Vector3(radius * 0.024f, radius * 0.17f, radius * 0.024f) };
        foreach (var dz in new[] { -radius * 0.12f, radius * 0.12f })
        {
            var p = center + along * dz + outward * (radius * 0.04f) + Vector3.Up * (radius * 0.11f);
            woodSt.AppendFrom(post, 0, new Transform3D(basis, p));
        }

        var roof = new BoxMesh { Size = new Vector3(radius * 0.21f, radius * 0.024f, radius * 0.34f) };
        var roofTilt = basis * new Basis(Vector3.Forward, Mathf.DegToRad(10f));
        redSt.AppendFrom(roof, 0, new Transform3D(roofTilt, center + outward * (radius * 0.03f) + Vector3.Up * (radius * 0.205f)));

        var sign = new BoxMesh { Size = new Vector3(radius * 0.018f, radius * 0.046f, radius * 0.16f) };
        creamSt.AppendFrom(sign, 0, new Transform3D(basis, center + outward * (radius * 0.02f) + Vector3.Up * (radius * 0.155f)));
    }

    private static List<TrainRouteExport> BuildScenicTrainRoutes(
        string[][] rawRoutes,
        Dictionary<string, Vector3> anchors,
        IReadOnlyDictionary<string, HexCell3D> cells,
        float radius)
    {
        // Build 2 true zero-reversal closed scenic loops along the exact baked railway graph!
        // Loop 1 (Northern & Central Express): A15 -> E10 -> E8 -> C10 -> L8 -> K10 -> A15
        var northernLoop = new[]
        {
            "A15", "A11", "A12", "E10", "E9", "E8",
            "E5", "E1", "C11", "C10",
            "C12", "L4", "L3", "L6", "L8",
            "L10", "K10", "B3", "B4", "A17", "A14"
        };

        // Loop 2 (Grand Southern Scenic Express): F4 -> G5 -> H4 -> I1 -> J4 -> K9 -> A15 -> F4
        var southernLoop = new[]
        {
            "F4", "F8", "G2", "G5",
            "G6", "B33", "H4",
            "H3", "H2", "H1", "I4", "I3", "I2", "I1",
            "B24", "J6", "J4",
            "J2", "K9",
            "K10", "B3", "B4", "A17", "A14", "A15",
            "A11", "A12", "E10"
        };

        var exports = new List<TrainRouteExport>();
        foreach (var (stations, seq) in new[]
        {
            (new[] { "A15", "E8", "C10", "L8" }, northernLoop),
            (new[] { "F4", "G5", "H4", "I1", "J4", "K9", "A15" }, southernLoop),
        })
        {
            var validSeq = seq.Where(anchors.ContainsKey).ToList();
            if (validSeq.Count < 3) continue;
            // Close the loop seamlessly by wrapping first & second waypoint for smooth seam filleting
            var closedSeq = new List<string>(validSeq) { validSeq[0], validSeq[1] };
            var ctrl = BuildControlPointsForChain(closedSeq, anchors, cells, radius);
            var smooth = SmoothPolylineWithFillets(ctrl, radius);
            // Trim trailing wrap segment back to exact loop start so closure is silky continuous
            var endIdx = smooth.Count - 1;
            var startPt = smooth[0];
            var bestCloseIdx = endIdx;
            var bestDist = float.MaxValue;
            for (var i = smooth.Count / 2; i < smooth.Count; i++)
            {
                var d = smooth[i].DistanceSquaredTo(startPt);
                if (d < bestDist) { bestDist = d; bestCloseIdx = i; }
            }
            var loopPts = smooth.GetRange(0, bestCloseIdx + 1);
            var dense = ResamplePolyline(loopPts, radius * 0.14f);
            exports.Add(new TrainRouteExport
            {
                Stations = stations,
                Points = dense.Select(p => new[]
                {
                    MathF.Round(p.X, 4),
                    MathF.Round(radius * 0.040f, 4),
                    MathF.Round(p.Z, 4)
                }).ToArray()
            });
        }
        return exports;
    }

    private static void ClearObstaclesAlongTracks(
        IReadOnlyDictionary<string, HexCell3D> cells,
        List<Vector3> clearancePoints,
        float radius)
    {
        var vegClearSq = (radius * 0.56f) * (radius * 0.56f);
        var propClearSq = (radius * 0.46f) * (radius * 0.46f);

        foreach (var cell in cells.Values)
        {
            // 1. Prune/nudge scattered LocalVegetation trees/rocks on ALL cells near ANY rail point
            var localVeg = cell.GetNodeOrNull<Node3D>("VisualRoot/DecorationRoot/LocalVegetation");
            if (localVeg != null)
            {
                foreach (var prop in localVeg.GetChildren().OfType<Node3D>())
                    NudgeOrHideProp(prop, cell, clearancePoints, vegClearSq, radius);
            }

            // 2. On plain / non-landmark cells (e.g. H2 crystals, E9/L3 pines), ALSO check
            //    OrigamiAsset/Decoration sub-props so crystals & pines never get impaled by rails!
            var art = cell.Data != null ? OrigamiArtCatalog.Resolve(cell.Data) : null;
            var isNamedLandmark = art != null && art.Id != "everfree";
            if (!isNamedLandmark)
            {
                var dec = cell.GetNodeOrNull<Node3D>("VisualRoot/CustomVisualRoot/OrigamiAsset/Decoration");
                if (dec != null)
                {
                    foreach (var child in dec.GetChildren().OfType<Node3D>())
                        NudgeOrHideProp(child, cell, clearancePoints, propClearSq, radius);
                }
            }
        }
    }

    private static void NudgeOrHideProp(
        Node3D prop,
        HexCell3D cell,
        List<Vector3> clearancePoints,
        float clearDistSq,
        float radius)
    {
        // Use actual world AABB center (not just GlobalPosition!) so offset meshes like H1/H2 crystals are accurately detected!
        var pPos = ComputeWorldVisualCenter(prop);
        Vector3 nearest = Vector3.Zero;
        var minSq = float.MaxValue;
        foreach (var cp in clearancePoints)
        {
            var dx = pPos.X - cp.X;
            var dz = pPos.Z - cp.Z;
            var dSq = dx * dx + dz * dz;
            if (dSq < minSq) { minSq = dSq; nearest = cp; }
        }
        if (minSq >= clearDistSq) return;

        // Try nudging prop gently sideways away from the rail while keeping it inside its hex!
        var away = new Vector3(pPos.X - nearest.X, 0f, pPos.Z - nearest.Z);
        if (away.LengthSquared() < 1e-5f) away = Vector3.Right;
        away = away.Normalized();
        var shift = new Vector3(nearest.X + away.X * radius * 0.50f - pPos.X, 0f, nearest.Z + away.Z * radius * 0.50f - pPos.Z);
        var candidateCenter = pPos + shift;
        var fromHexCenter = new Vector2(candidateCenter.X - cell.GlobalPosition.X, candidateCenter.Z - cell.GlobalPosition.Z).Length();

        if (fromHexCenter < radius * 0.78f && IsFarFromAll(candidateCenter, clearancePoints, clearDistSq))
        {
            prop.GlobalPosition += shift;
        }
        else
        {
            prop.Visible = false;
        }
    }

    private static Vector3 ComputeWorldVisualCenter(Node3D node)
    {
        var has = false;
        var sum = Vector3.Zero;
        var count = 0;
        void Walk(Node n)
        {
            if (n is MeshInstance3D mi && mi.Mesh != null)
            {
                var c = mi.GlobalTransform * mi.Mesh.GetAabb().GetCenter();
                sum += c;
                count++;
                has = true;
            }
            foreach (var ch in n.GetChildren()) Walk(ch);
        }
        Walk(node);
        return has && count > 0 ? sum / count : node.GlobalPosition;
    }

    private static bool IsFarFromAll(Vector3 p, List<Vector3> pts, float minSq)
    {
        foreach (var q in pts)
        {
            var dx = p.X - q.X;
            var dz = p.Z - q.Z;
            if (dx * dx + dz * dz < minSq) return false;
        }
        return true;
    }

    private static SurfaceTool BeginTool(Material material)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetMaterial(material);
        return st;
    }

    private static void AddQuadOutward(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outwardNormal)
    {
        AddTriOutward(st, a, b, c, outwardNormal);
        AddTriOutward(st, a, c, d, outwardNormal);
    }

    private static void AddTriOutward(SurfaceTool st, Vector3 x, Vector3 y, Vector3 z, Vector3 outwardNormal)
    {
        // Godot front faces are CW: (y - x).Cross(z - x) points INWARD, so flip if Dot(outwardNormal) > 0
        if ((y - x).Cross(z - x).Dot(outwardNormal) > 0f) (y, z) = (z, y);
        st.SetNormal(outwardNormal);
        st.AddVertex(x);
        st.AddVertex(y);
        st.AddVertex(z);
    }

    private static void AddMesh(Node3D parent, string name, SurfaceTool st, GeometryInstance3D.ShadowCastingSetting shadow)
    {
        var mesh = st.Commit();
        if (mesh == null || mesh.GetSurfaceCount() == 0) return;
        parent.AddChild(new MeshInstance3D { Name = name, Mesh = mesh, CastShadow = shadow });
    }
}
