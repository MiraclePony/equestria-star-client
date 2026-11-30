using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using EquestriaStar.Api;
using EquestriaStar.Game.Map;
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
