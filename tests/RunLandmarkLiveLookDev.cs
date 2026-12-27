using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using EquestriaStar.Api;
using EquestriaStar.Game.Map;
using EquestriaStar.Game.Map.VisualRuntime;
using Godot;

/// <summary>
/// 加载真实烘焙的 P9 阳光折纸正式棋盘（official-map-visual.pck），对指定格子代码（环境变量 LANDMARK_LOOKDEV_CELLS，
/// 默认 C9,E2,F3）拍摄实机 Forward+ 棋盘全景与近景特写，供美术验收。
/// </summary>
public partial class RunLandmarkLiveLookDev : SceneTree
{
    public override void _Initialize() => Callable.From(() => { _ = RunAsync(); }).CallDeferred();

    private async Task RunAsync()
    {
        try
        {
            var outDir = System.Environment.GetEnvironmentVariable("LANDMARK_LOOKDEV_DIR");
            if (string.IsNullOrWhiteSpace(outDir))
            {
                outDir = ProjectSettings.GlobalizePath("res://artifacts/select-balloon-lookdev");
            }
            Directory.CreateDirectory(outDir);

            var cellsRaw = System.Environment.GetEnvironmentVariable("LANDMARK_LOOKDEV_CELLS");
            var cellCodes = string.IsNullOrWhiteSpace(cellsRaw)
                ? new[] { "C9", "E2", "F3" }
                : cellsRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            var json = Godot.FileAccess.GetFileAsString("res://tests/fixtures/main-map-20261024.json");
            var envelope = JsonSerializer.Deserialize<ApiEnvelope<GameMapDto>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            var map = envelope!.Data!;

            var loadResult = OfficialMapStaticVisualLoader.Load(map);
            if (!loadResult.Ok || loadResult.Instance == null || loadResult.Contract == null)
            {
                GD.PushError("STATIC_MAP_LOAD_FAILED: " + loadResult.Error);
                Quit(1);
                return;
            }

            var stage = new Node3D { Name = "LiveLookDevStage" };
            Root.AddChild(stage);
            stage.AddChild(loadResult.Instance);

            MapVisualRuntime? runtime = null;
            if (System.Environment.GetEnvironmentVariable("LANDMARK_LOOKDEV_DELIGHTS") == "1")
            {
                var rtScene = GD.Load<PackedScene>("res://scenes/game/map/visual_runtime/MapVisualRuntime.tscn");
                if (rtScene != null)
                {
                    runtime = rtScene.Instantiate<MapVisualRuntime>();
                    stage.AddChild(runtime);
                    runtime.AttachMap(loadResult.Instance);
                }
            }

            var cam = new Camera3D
            {
                Name = "LookDevCam",
                Projection = Camera3D.ProjectionType.Orthogonal,
                Near = 0.05f,
                Far = 200f
            };
            stage.AddChild(cam);
            cam.MakeCurrent();

            // 1) Full P9 Board Overview
            var bounds = loadResult.Contract.VisualBounds;
            var center = bounds.Position + bounds.Size * 0.5f;
            var overviewDir = new Vector3(0.0f, 1.45f, 1.0f).Normalized();
            cam.GlobalPosition = center + overviewDir * 24f;
            cam.LookAt(center, Vector3.Up);
            cam.Size = 15.6f;
            await Capture(Path.Combine(outDir, "live_p9_board_overview.png"));

            // 2) Crisp 3/4 close-ups for each requested landmark cell!
            var closeDir = new Vector3(0.32f, 1.15f, 1.05f).Normalized();
            foreach (var code in cellCodes)
            {
                if (!loadResult.Contract.Anchors.TryGetValue(code, out var anchor))
                {
                    GD.PushWarning($"CELL_NOT_FOUND {code}");
                    continue;
                }

                var target = anchor.CellTransform.Origin + new Vector3(0f, 0.25f, 0f);
                cam.GlobalPosition = target + closeDir * 8.5f;
                cam.LookAt(target, Vector3.Up);
                cam.Size = 2.05f;
                await Capture(Path.Combine(outDir, $"live_p9_{code}.png"));
            }

            if (runtime != null)
            {
                runtime.AdvanceForTesting(0.75);
                runtime.TriggerTrainWhistleForTesting(0);
                runtime.TriggerTrainWhistleForTesting(0); // combo 2 -> rainbow steam!
                runtime.AdvanceForTesting(0.18);
                var trainPos = runtime.DelightsSnapshot.FirstTrainPosition;
                cam.GlobalPosition = trainPos + new Vector3(0f, 0.14f, 0f) + closeDir * 7.5f;
                cam.LookAt(trainPos + new Vector3(0f, 0.14f, 0f), Vector3.Up);
                cam.Size = 1.95f;
                await Capture(Path.Combine(outDir, "live_train_whistle.png"));

                // Showcase 2: Ponyville signature 3D toys (Cupcake + Apples + Gold Coins + Steam!)
                runtime.TriggerCellEasterEgg("A13", "方糖屋", null);
                runtime.TriggerCellEasterEgg("A4", "甜苹果园", null);
                runtime.TriggerCellEasterEgg("A9", "集市", null);
                runtime.TriggerCellEasterEgg("A15", "小马谷火车站", new[] { "STATION" });
                runtime.AdvanceForTesting(0.22);
                var a9 = loadResult.Contract.Anchors["A9"].CellTransform.Origin;
                cam.GlobalPosition = a9 + new Vector3(0.25f, 0.30f, 0.25f) + closeDir * 8.5f;
                cam.LookAt(a9 + new Vector3(0.25f, 0.30f, 0.25f), Vector3.Up);
                cam.Size = 2.65f;
                await Capture(Path.Combine(outDir, "live_delight_ponyville_toys.png"));

                // Showcase 3: Weather Factory 3D Origami Rainbow Arch + Crystal Empire floating Crystal Heart & Magic Ring!
                runtime.TriggerCellEasterEgg("L7", "天气工厂", null);
                runtime.TriggerCellEasterEgg("C10", "水晶帝国", null);
                runtime.TriggerBirdForTesting(0);
                runtime.AdvanceForTesting(0.22);
                var l7 = loadResult.Contract.Anchors["L7"].CellTransform.Origin;
                var c10 = loadResult.Contract.Anchors["C10"].CellTransform.Origin;
                var midSky = (l7 + c10) * 0.5f + new Vector3(0f, 0.35f, 0f);
                cam.GlobalPosition = midSky + closeDir * 9.0f;
                cam.LookAt(midSky, Vector3.Up);
                cam.Size = 3.25f;
                await Capture(Path.Combine(outDir, "live_delight_weather_crystal.png"));

                // Showcase 4: Origami Paper Sailboat hopping with hex water ripple + splash droplets!
                runtime.TriggerSailboatForTesting(0);
                runtime.AdvanceForTesting(0.18);
                var boatPos = runtime.DelightsSnapshot.FirstSailboatPosition;
                cam.GlobalPosition = boatPos + new Vector3(0f, 0.15f, 0f) + closeDir * 7.5f;
                cam.LookAt(boatPos + new Vector3(0f, 0.15f, 0f), Vector3.Up);
                cam.Size = 2.15f;
                await Capture(Path.Combine(outDir, "live_delight_sailboat_ripple.png"));

                runtime.DetachMap();
            }

            GD.Print("LANDMARK_LIVE_LOOKDEV_DONE");
            Quit(0);
        }
        catch (Exception ex)
        {
            GD.PushError("LANDMARK_LIVE_LOOKDEV_ERROR: " + ex);
            Quit(1);
        }
    }

    private async Task Capture(string path)
    {
        for (var i = 0; i < 4; i++)
        {
            await ToSignal(this, SignalName.ProcessFrame);
        }
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var img = Root.GetViewport().GetTexture().GetImage();
        img.SavePng(path);
        GD.Print($"SAVED_LIVE={path}");
    }
}
