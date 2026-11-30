using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using EquestriaStar.Api;
using EquestriaStar.Game.Map;
using EquestriaStar.State;
using EquestriaStar.UI;
using Godot;

/// <summary>
/// 选角 3D 卡环 + 中央折纸热气球 + 热气球起飞穿云降落棋盘 全流程实机出图（不连服务端）。
/// 输出到 artifacts/select-balloon-lookdev/。
/// 用法：godot --path . --rendering-method forward_plus --resolution 1920x1080 --script res://tests/RunSelectBalloonLookDev.cs
/// </summary>
public partial class RunSelectBalloonLookDev : SceneTree
{
    public override void _Initialize()
    {
        Callable.From(() => { _ = RunAsync(); }).CallDeferred();
    }

    private async Task RunAsync()
    {
        try
        {
            var outDir = ProjectSettings.GlobalizePath("res://artifacts/select-balloon-lookdev");
            System.IO.Directory.CreateDirectory(outDir);

            var api = Root.GetNode<ApiClient>("ApiClient");
            var session = Root.GetNode<Session>("Session");
            var transport = new DemoTransport();
            BookParallax.Enabled = false;
            PageTurn.Enabled = false;
            CharacterRingStage.Enabled = true;
            BalloonLoadingTransition.Enabled = true;
            api.SetTransportForTests(transport);

            session.SetAuth(new LoginResponseDto
            {
                AccessToken = "lookdev",
                User = new UserDto { UserId = 1, Username = "pony_star", Nickname = "小星" }
            });
            session.SetCurrentRoom(10, "小马镇周末局");

            var app = GD.Load<PackedScene>("res://scenes/app/App.tscn").Instantiate<App>();
            Root.AddChild(app);
            await Frames(8);

            // 1) 进入选角页：先定格「卡牌刚从书里飞出来」中途时刻
            CharacterRingStage.ForcedIntroTime = 0.52f;
            CharacterRingStage.ForcedIdleClock = 0.52f;
            app.ShowCharacterSelect();
            await Frames(28);
            await Capture($"{outDir}/01_cards_flying_in.png", 6);

            // 2) 卡环展开静止态（11 张牌环绕中央折纸热气球）
            CharacterRingStage.ForcedIntroTime = 3.0f;
            CharacterRingStage.ForcedIdleClock = 1.2f;
            var select = FindChild<CharacterSelectScreen>(app)!;
            select.RingStage?.ForceEvaluateForLookDev();
            await Capture($"{outDir}/02_ring_idle.png", 10);

            // 3) 旋转选到「机遇骰子」（index 0）
            var rightBtn = select.GetNode<Button>("RootMargin/Layout/CarouselFrame/RightButton");
            rightBtn.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(26);
            select.RingStage?.ForceEvaluateForLookDev();
            await Capture($"{outDir}/03_ring_rotated.png", 10);

            // 3b) 鼠标悬停到「机遇骰子」角色卡：展示右侧高清卡面 + 六维数值 + 特权技能与角色介绍面板
            CharacterRingStage.ForcedHoverIndex = 0;
            select.RingStage?.ForceEvaluateForLookDev();
            await Capture($"{outDir}/03b_hover_skill_inspector.png", 10);
            CharacterRingStage.ForcedHoverIndex = null;

            // 4) 点击确定：选中卡飞入吊篮化为 3D 木雕「机遇骰子」站进热气球预热
            var confirmBtn = select.GetNode<Button>("RootMargin/Layout/ConfirmRow/ConfirmButton");
            CharacterRingStage.ForcedMountProgress = 1.0f;
            confirmBtn.EmitSignal(BaseButton.SignalName.Pressed);
            await Frames(24);
            select.RingStage?.ForceEvaluateForLookDev();
            await Capture($"{outDir}/04_card_mounted_warmup.png", 10);

            // 清除选角定格，触发全员选完进入对局 → 播放热气球从平放书本上方起飞的过场
            CharacterRingStage.ForcedIntroTime = null;
            CharacterRingStage.ForcedIdleClock = null;
            CharacterRingStage.ForcedMountProgress = null;
            CharacterRingStage.ForcedHoverIndex = null;
            session.SetCurrentGame(100);
            app.ShowGame();
            await Frames(6);

            var transition = app.GetNodeOrNull<BalloonLoadingTransition>("BalloonLoadingTransition");
            if (transition == null)
            {
                throw new InvalidOperationException("BalloonLoadingTransition 未创建。");
            }

            // 暂停自动时间推进，逐阶段精确出图
            transition.SetProcess(false);

            // 5) 起飞段中途（热气球载着 3D 木雕角色从平放的 3D 立体书上方升空进入蓝天！）
            transition.ForceEvaluateStageForLookDev(BalloonLoadingTransition.Phase.Takeoff, 0.92f);
            await Capture($"{outDir}/05_takeoff_ascent.png", 10);

            // 6) 云海加载巡航段（阳光折纸云海 + 底部加载纸签）
            transition.ForceEvaluateStageForLookDev(BalloonLoadingTransition.Phase.CloudCruise, 1.15f);
            await Capture($"{outDir}/06_cloud_cruise_loading.png", 10);

            // 等待真实 P9 3D 棋盘在后台加载完成
            var gameScreen = FindChild<GameScreen>(app)!;
            for (var i = 0; i < 360 && (gameScreen.MapScene.IsLoading || gameScreen.MapScene.CellsById.Count == 0); i++)
            {
                await Frames(1);
            }

            GD.Print($"LOOKDEV_MAP_READY cells={gameScreen.MapScene.CellsById.Count} static={gameScreen.MapScene.IsUsingStaticVisual}");

            // 7) 穿云俯视降落段（折纸云向四周推开，露出真实 P9 小马国棋盘，热气球下降向小马镇）
            transition.ForceEvaluateStageForLookDev(BalloonLoadingTransition.Phase.BoardLanding, 1.35f);
            await Capture($"{outDir}/07_clouds_parting_board.png", 12);

            // 8) 落地拉远全图段（接近正式棋盘构图）
            transition.ForceEvaluateStageForLookDev(BalloonLoadingTransition.Phase.BoardLanding, 3.45f);
            await Capture($"{outDir}/08_board_landing_overview.png", 12);

            // 9) 过场交接完成：展示真实棋盘上各位玩家的手工木雕 3D 角色棋子特写！
            transition.ForceCleanupAndFree();
            await Frames(12);
            // 拉近相机到小马镇 A1-A3 一带，直观验收真实木雕棋子在棋盘上的效果
            if (gameScreen.MapScene.CellsById.TryGetValue(100001, out var a1))
            {
                gameScreen.MapScene.CameraController.Position = new Vector3(a1.GlobalPosition.X, 0f, a1.GlobalPosition.Z);
                gameScreen.MapScene.CameraController.Camera.Size = 3.2f;
                gameScreen.MapScene.CameraController.SetProcess(false);
            }
            await Capture($"{outDir}/09_board_pieces_closeup.png", 10);

            GD.Print("SELECT_BALLOON_LOOKDEV_DONE");
        }
        catch (Exception ex)
        {
            GD.PushError($"SELECT_BALLOON_LOOKDEV_FAILED {ex}");
        }

        Quit();
    }

    private async Task Frames(int count)
    {
        for (var i = 0; i < count; i++)
        {
            await ToSignal(this, SignalName.ProcessFrame);
        }
    }

    private async Task Capture(string path, int waitFrames = 8)
    {
        await Frames(waitFrames);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var img = Root.GetViewport().GetTexture().GetImage();
        img.SavePng(path);
        GD.Print($"SELECT_BALLOON_CAPTURE {path} {img.GetWidth()}x{img.GetHeight()}");
    }

    private static T? FindChild<T>(Node node) where T : Node
    {
        foreach (var child in node.GetChildren())
        {
            if (child is T match) return match;
            var nested = FindChild<T>(child);
            if (nested != null) return nested;
        }
        return null;
    }

    private sealed class DemoTransport : IApiTransport
    {
        private readonly RoomDetailDto _room = new()
        {
            RoomId = 10,
            RoomName = "小马镇周末局",
            OwnerUserId = 1,
            OwnerNickname = "小星",
            Status = "CHARACTER_SELECTING",
            CurrentPlayers = 4,
            MaxPlayers = 5,
            CharacterSelectionDeadline = DateTime.Now.AddSeconds(55).ToString("yyyy-MM-ddTHH:mm:ss.ffffff"),
            Members =
            [
                new() { UserId = 1, Nickname = "小星", SeatNo = 1, MemberRole = "OWNER", ReadyStatus = "READY", SelectedCharacterId = null },
                new() { UserId = 2, Nickname = "云卷", SeatNo = 2, MemberRole = "MEMBER", ReadyStatus = "READY", SelectedCharacterId = 102 },
                new() { UserId = 3, Nickname = "风蹄", SeatNo = 3, MemberRole = "MEMBER", ReadyStatus = "READY", SelectedCharacterId = 109 },
                new() { UserId = 4, Nickname = "莓露", SeatNo = 4, MemberRole = "MEMBER", ReadyStatus = "READY", SelectedCharacterId = null }
            ]
        };

        public Task<ApiResult<T>> RequestJsonAsync<T>(HttpClient.Method method, string path, object? body, bool authorized, IReadOnlyDictionary<string, string?>? query)
        {
            if (path == "/characters" && typeof(T) == typeof(List<CharacterDto>))
            {
                List<CharacterDto> list =
                [
                    new() { CharacterId = 101, Code = "INITIAL_CHANCE_DICE", Name = "机遇骰子", CharacterType = "INITIAL" },
                    new() { CharacterId = 102, Code = "INITIAL_BIG_BRIAN", Name = "大布莱恩", CharacterType = "INITIAL" },
                    new() { CharacterId = 103, Code = "INITIAL_ORANGE_FEATHER", Name = "橙羽", CharacterType = "INITIAL" },
                    new() { CharacterId = 104, Code = "INITIAL_XUN_YU", Name = "循雨", CharacterType = "INITIAL" },
                    new() { CharacterId = 105, Code = "INITIAL_HONG_FANG", Name = "红方", CharacterType = "INITIAL" },
                    new() { CharacterId = 106, Code = "INITIAL_EGG_WHITE", Name = "蛋黄", CharacterType = "INITIAL" },
                    new() { CharacterId = 107, Code = "INITIAL_TURBID_STAR", Name = "浊星", CharacterType = "INITIAL" },
                    new() { CharacterId = 108, Code = "INITIAL_EQUATIONS", Name = "正负等式", CharacterType = "INITIAL" },
                    new() { CharacterId = 109, Code = "INITIAL_YE_LING", Name = "夜灵", CharacterType = "INITIAL" },
                    new() { CharacterId = 110, Code = "INITIAL_DAN_QING", Name = "丹青", CharacterType = "INITIAL" }
                ];
                return Task.FromResult(ApiResult<T>.Success((T)(object)list, "ok", 200));
            }

            if (path.StartsWith("/rooms/10/select-character", StringComparison.Ordinal))
            {
                var prop = body?.GetType().GetProperty("selectedCharacterId");
                if (prop?.GetValue(body) is long cid)
                {
                    _room.Members![0].SelectedCharacterId = cid;
                }
                return Task.FromResult(ApiResult<T>.Success(default, "ok", 200));
            }

            if (path == "/rooms/10" && typeof(T) == typeof(RoomDetailDto))
            {
                return Task.FromResult(ApiResult<T>.Success((T)(object)_room, "ok", 200));
            }

            if (typeof(T) == typeof(GameMapDto))
            {
                var json = FileAccess.GetFileAsString("res://tests/fixtures/main-map-20261024.json");
                var envelope = JsonSerializer.Deserialize<ApiEnvelope<GameMapDto>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                return Task.FromResult(ApiResult<T>.Success((T)(object)envelope!.Data!, "ok", 200));
            }

            if (typeof(T) == typeof(PlayerViewResponseDto))
            {
                var view = new PlayerViewResponseDto
                {
                    GameId = 100,
                    GameStatus = "RUNNING",
                    CurrentRound = 1,
                    CurrentTurnUserId = 1,
                    StateVersion = 1,
                    EngineState = new EngineStateDto { Phase = "START" },
                    Players =
                    [
                        new() { PlayerId = 1001, UserId = 1, Nickname = "小星", TurnOrder = 1, CurrentCellId = 100001, InitialCharacterCode = "INITIAL_CHANCE_DICE", InitialCharacterName = "机遇骰子", Coins = 10, Prestige = 0, EffectiveAttributes = new EffectiveAttributesDto { Strength = 2, Speed = 2, Social = 3, Charm = 3, Magic = 2, Mind = 2 } },
                        new() { PlayerId = 1002, UserId = 2, Nickname = "云卷", TurnOrder = 2, CurrentCellId = 100001, InitialCharacterCode = "INITIAL_HONG_FANG", InitialCharacterName = "红方", Coins = 10, Prestige = 0, EffectiveAttributes = new EffectiveAttributesDto { Strength = 3, Speed = 2, Social = 2, Charm = 2, Magic = 2, Mind = 3 } },
                        new() { PlayerId = 1003, UserId = 3, Nickname = "风蹄", TurnOrder = 3, CurrentCellId = 100002, InitialCharacterCode = "INITIAL_DAN_QING", InitialCharacterName = "丹青", Coins = 10, Prestige = 0, EffectiveAttributes = new EffectiveAttributesDto { Strength = 2, Speed = 3, Social = 2, Charm = 3, Magic = 3, Mind = 2 } },
                        new() { PlayerId = 1004, UserId = 4, Nickname = "莓露", TurnOrder = 4, CurrentCellId = 100002, InitialCharacterCode = "INITIAL_YE_LING", InitialCharacterName = "夜灵", Coins = 10, Prestige = 0, EffectiveAttributes = new EffectiveAttributesDto { Strength = 3, Speed = 3, Social = 2, Charm = 2, Magic = 2, Mind = 2 } }
                    ]
                };
                return Task.FromResult(ApiResult<T>.Success((T)(object)view, "ok", 200));
            }

            return Task.FromResult(ApiResult<T>.Failure("离线出图模式", "LOOKDEV", 404));
        }
    }
}
