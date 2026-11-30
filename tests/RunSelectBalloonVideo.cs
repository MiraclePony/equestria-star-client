using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using EquestriaStar.Api;
using EquestriaStar.State;
using EquestriaStar.UI;
using Godot;

/// <summary>
/// 选角页开始的全流程 1080p/30fps 效果展示录屏器（不连后端，确定性固定帧步进，零掉帧）：
/// 1) 角色卡从立体书飞出排成大圆环 + 中央热气球升起
/// 2) 旋转圆环浏览角色卡（展示高清牌面、他人占用灰显与3D前后遮挡）
/// 3) 点击确定 → 角色卡飞入吊篮并化为 3D 手工木雕小马模型站在热气球里预热悬停
/// 4) 全员选完 → 热气球载着 3D 木雕小马起飞入云 → 云海加载巡航 → 宣传片风格穿云降落真实 P9 棋盘
/// 5) 过场交接完成 → 镜头顺滑推近小马镇，展示棋盘上 4 位玩家的真实 3D 木雕棋子与纸艺 HUD
///
/// 用法：
///   godot --path . --rendering-method forward_plus --resolution 1920x1080 --fixed-fps 30 --script res://tests/RunSelectBalloonVideo.cs
/// 帧序列输出到 artifacts/select-balloon-video/frames/f_XXXX.jpg，之后用 ffmpeg 合成 MP4。
/// </summary>
public partial class RunSelectBalloonVideo : SceneTree
{
    private const int Fps = 30;
    private string _frameDir = "";
    private int _frameIndex;

    public override void _Initialize()
    {
        Callable.From(() => { _ = RunAsync(); }).CallDeferred();
    }

    private async Task RunAsync()
    {
        try
        {
            var envFrameDir = System.Environment.GetEnvironmentVariable("SELECT_VIDEO_FRAME_DIR");
            _frameDir = !string.IsNullOrWhiteSpace(envFrameDir)
                ? envFrameDir
                : ProjectSettings.GlobalizePath("res://artifacts/select-balloon-video/frames");
            System.IO.Directory.CreateDirectory(_frameDir);
            foreach (var old in System.IO.Directory.GetFiles(_frameDir, "f_*.jpg"))
            {
                System.IO.File.Delete(old);
            }

            var startFromRoom = string.Equals(System.Environment.GetEnvironmentVariable("VIDEO_START_FROM_ROOM"), "1", StringComparison.Ordinal);
            var roomOnlyMode = string.Equals(System.Environment.GetEnvironmentVariable("VIDEO_ROOM_TRANSITION_ONLY"), "1", StringComparison.Ordinal);

            var api = Root.GetNode<ApiClient>("ApiClient");
            var session = Root.GetNode<Session>("Session");
            var transport = new VideoDemoTransport();
            BookParallax.Enabled = false;
            PageTurn.Enabled = false;
            CharacterRingStage.Enabled = true;
            BalloonLoadingTransition.Enabled = true;
            api.SetTransportForTests(transport);

            session.SetAuth(new LoginResponseDto
            {
                AccessToken = "video",
                User = new UserDto { UserId = 1, Username = "pony_star", Nickname = "小星" }
            });
            session.SetCurrentRoom(10, "小马镇周末局");

            var app = GD.Load<PackedScene>("res://scenes/app/App.tscn").Instantiate<App>();
            Root.AddChild(app);
            await WaitFrames(4);

            if (startFromRoom)
            {
                // 第 0 段：先停留在等待房间页（左页立体纸立牌舞台 + 右页角色表），再开启翻页动画无缝进入选角页！
                transport.SetRoomStatus("WAITING");
                app.ShowRoom();
                await WaitFrames(10);
                await RecordFrames(28); // 展示等待房间约 0.93s

                transport.SetRoomStatus("CHARACTER_SELECTING");
                PageTurn.Enabled = true;
                app.ShowCharacterSelect();
                // 0.86s 翻页 + 1.35s 书本俯视放平到桌面 + 11 枚立牌翻折立起 + 0.8s 静止停留展示！
                await RecordFrames(108);
                PageTurn.Enabled = false;

                if (roomOnlyMode)
                {
                    GD.Print($"VIDEO_FRAMES_DONE count={_frameIndex} fps={Fps} duration={_frameIndex / (float)Fps:0.2f}s");
                    Quit();
                    return;
                }
            }
            else
            {
                // 启动选角页，先定格在 t=0 等异步列表加载完，确保视频第 0 帧精准从“卡牌正要从书里飞出”开始。
                CharacterRingStage.ForcedIntroTime = 0f;
                CharacterRingStage.ForcedIdleClock = 0f;
                app.ShowCharacterSelect();
                await WaitFrames(10);

                // 释放定格，开始 30fps 逐帧录制！
                CharacterRingStage.ForcedIntroTime = null;
                CharacterRingStage.ForcedIdleClock = null;

                // 第 1 段（0.0s - 2.6s）：平放立体书镜头从俯视落低，热气球与 11 张折纸立牌沿凹槽立起！
                await RecordFrames(78);
            }

            var select = FindChild<CharacterSelectScreen>(app)
                ?? throw new InvalidOperationException("CharacterSelectScreen 未找到。");
            var leftBtn = select.GetNode<Button>("RootMargin/Layout/CarouselFrame/LeftButton");
            var rightBtn = select.GetNode<Button>("RootMargin/Layout/CarouselFrame/RightButton");
            var confirmBtn = select.GetNode<Button>("RootMargin/Layout/ConfirmRow/ConfirmButton");

            // 第 2 段（2.0s - 6.6s）：旋转圆环 + 模拟鼠标悬停查看高清卡面、技能特权与角色介绍
            // 先右转到「机遇骰子」并模拟鼠标移到角色卡上，滑出右侧高清技能详情面板
            rightBtn.EmitSignal(BaseButton.SignalName.Pressed);
            await RecordFrames(16);
            CharacterRingStage.ForcedHoverIndex = 0;
            await RecordFrames(42);
            CharacterRingStage.ForcedHoverIndex = -1;
            await RecordFrames(8);

            // 旋转到「丹青」并悬停查看丹青的高清卡面与技能介绍
            leftBtn.EmitSignal(BaseButton.SignalName.Pressed);
            await RecordFrames(12);
            leftBtn.EmitSignal(BaseButton.SignalName.Pressed);
            await RecordFrames(14);
            CharacterRingStage.ForcedHoverIndex = 9;
            await RecordFrames(36);
            CharacterRingStage.ForcedHoverIndex = -1;
            await RecordFrames(8);

            // 再旋回「机遇骰子」准备锁定
            rightBtn.EmitSignal(BaseButton.SignalName.Pressed);
            await RecordFrames(10);
            rightBtn.EmitSignal(BaseButton.SignalName.Pressed);
            await RecordFrames(14);
            CharacterRingStage.ForcedHoverIndex = null;

            // 第 3 段（6.6s - 8.3s）：点击确定 → 角色卡飞入吊篮化为 3D 木雕「机遇骰子」，热气球在平放书本上方预热悬停
            confirmBtn.EmitSignal(BaseButton.SignalName.Pressed);
            await RecordFrames(52);

            // 第 4 段（6.8s - ~16.1s）：全员选完进入对局 → 热气球起飞入云 → 云海加载 → 穿云降落真实 P9 棋盘 → 交接 HUD
            session.SetCurrentGame(100);
            app.ShowGame();

            var transition = app.GetNodeOrNull<BalloonLoadingTransition>("BalloonLoadingTransition");
            var maxTransitionFrames = Fps * 14; // 安全上限，防止异常死循环
            for (var i = 0; i < maxTransitionFrames; i++)
            {
                await CaptureCurrentFrame();
                if (transition == null || !GodotObject.IsInstanceValid(transition) || transition.CurrentPhase == BalloonLoadingTransition.Phase.Done)
                {
                    break;
                }
            }

            // 第 5 段（末尾 2.4s）：落地后全图停留片刻，再平滑推近小马镇展示 4 位玩家的 3D 木雕棋子！
            await RecordFrames(18);
            var gameScreen = FindChild<GameScreen>(app);
            if (gameScreen != null && gameScreen.MapScene.CellsById.TryGetValue(100001, out var a1))
            {
                var camCtrl = gameScreen.MapScene.CameraController;
                camCtrl.SetProcess(false);
                var startPos = camCtrl.Position;
                var endPos = new Vector3(a1.GlobalPosition.X + 0.35f, 0f, a1.GlobalPosition.Z);
                var startSize = camCtrl.Camera.Size;
                var endSize = 3.1f;

                const int zoomFrames = 38;
                for (var z = 1; z <= zoomFrames; z++)
                {
                    var u = PapercraftBalloonKit.SmootherStep((float)z / zoomFrames);
                    camCtrl.Position = startPos.Lerp(endPos, u);
                    camCtrl.Camera.Size = Mathf.Lerp(startSize, endSize, u);
                    await CaptureCurrentFrame();
                }

                await RecordFrames(26);
            }

            GD.Print($"VIDEO_FRAMES_DONE count={_frameIndex} fps={Fps} duration={_frameIndex / (float)Fps:0.2f}s");
        }
        catch (Exception ex)
        {
            GD.PushError($"VIDEO_RECORD_FAILED {ex}");
        }

        Quit();
    }

    private async Task WaitFrames(int count)
    {
        for (var i = 0; i < count; i++)
        {
            await ToSignal(this, SignalName.ProcessFrame);
        }
    }

    private async Task RecordFrames(int count)
    {
        for (var i = 0; i < count; i++)
        {
            await CaptureCurrentFrame();
        }
    }

    private async Task CaptureCurrentFrame()
    {
        await ToSignal(this, SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var img = Root.GetViewport().GetTexture().GetImage();
        img.SaveJpg($"{_frameDir}/f_{_frameIndex:0000}.jpg", 0.96f);
        _frameIndex++;
        if (_frameIndex % 30 == 0)
        {
            GD.Print($"VIDEO_PROGRESS frame={_frameIndex} ({_frameIndex / (float)Fps:0.1f}s)");
        }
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

    private sealed class VideoDemoTransport : IApiTransport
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
            CharacterSelectionDeadline = DateTime.Now.AddSeconds(58).ToString("yyyy-MM-ddTHH:mm:ss.ffffff"),
            Members =
            [
                new() { UserId = 1, Nickname = "小星", SeatNo = 1, MemberRole = "OWNER", ReadyStatus = "READY", SelectedCharacterId = null },
                new() { UserId = 2, Nickname = "云卷", SeatNo = 2, MemberRole = "MEMBER", ReadyStatus = "READY", SelectedCharacterId = 102 },
                new() { UserId = 3, Nickname = "风蹄", SeatNo = 3, MemberRole = "MEMBER", ReadyStatus = "READY", SelectedCharacterId = 109 },
                new() { UserId = 4, Nickname = "莓露", SeatNo = 4, MemberRole = "MEMBER", ReadyStatus = "READY", SelectedCharacterId = null }
            ]
        };

        public void SetRoomStatus(string status) => _room.Status = status;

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

            return Task.FromResult(ApiResult<T>.Failure("录屏离线模式", "VIDEO", 404));
        }
    }
}
