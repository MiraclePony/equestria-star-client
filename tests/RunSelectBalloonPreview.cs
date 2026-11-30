using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using EquestriaStar.Api;
using EquestriaStar.State;
using EquestriaStar.UI;
using Godot;

/// <summary>
/// 离线交互演示窗口（不连后端）：
/// 打开即可完整交互体验「房间翻书进入选角 → 角色卡从书里飞出成环 → 旋转选角 → 点确定把角色卡挂到热气球预热 → 全员选完热气球起飞穿云 → 降落到真实 P9 小马国棋盘」。
/// 用法：godot --path . --rendering-method forward_plus --resolution 1600x900 --script res://tests/RunSelectBalloonPreview.cs
/// </summary>
public partial class RunSelectBalloonPreview : SceneTree
{
    private App _app = null!;
    private PreviewTransport _transport = null!;
    private Session _session = null!;
    private Button _launchBtn = null!;
    private Button _replayBtn = null!;
    private Label _hintLabel = null!;

    public override void _Initialize()
    {
        Callable.From(() => { _ = StartPreviewAsync(); }).CallDeferred();
    }

    private async Task StartPreviewAsync()
    {
        var api = Root.GetNode<ApiClient>("ApiClient");
        _session = Root.GetNode<Session>("Session");
        _transport = new PreviewTransport();
        api.SetTransportForTests(_transport);

        _session.SetAuth(new LoginResponseDto
        {
            AccessToken = "preview",
            User = new UserDto { UserId = 1, Username = "pony_star", Nickname = "小星" }
        });
        _session.SetCurrentRoom(10, "小马镇周末局");

        _app = GD.Load<PackedScene>("res://scenes/app/App.tscn").Instantiate<App>();
        Root.AddChild(_app);
        BuildPreviewControls();

        // 先停在房间页片刻，再演示翻书进入选角页！
        PageTurn.Enabled = false;
        _app.ShowRoom();
        for (var i = 0; i < 18; i++)
        {
            await ToSignal(this, SignalName.ProcessFrame);
        }

        PageTurn.Enabled = true;
        EnterSelectFlow();
    }

    private void EnterSelectFlow()
    {
        _transport.ResetForSelect();
        _app.ShowCharacterSelect();
        _launchBtn.Visible = true;
        _hintLabel.Text = "离线演示：拖拽/滚轮/点击旋转卡环 → 点「确定」把角色卡挂到热气球 → 点右上按钮触发全员选完起飞";
    }

    private void TriggerTakeoff()
    {
        _launchBtn.Visible = false;
        _hintLabel.Text = "正在播放：热气球起飞入云 → 加载巡航 → 穿云降落真实 P9 棋盘…";
        _session.SetCurrentGame(100);
        _app.ShowGame();
    }

    private void BuildPreviewControls()
    {
        var layer = new CanvasLayer { Name = "PreviewBarLayer", Layer = 60 };
        Root.AddChild(layer);

        var bar = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        bar.AddThemeConstantOverride("separation", 10);
        bar.AnchorLeft = 0f;
        bar.AnchorRight = 1f;
        bar.AnchorTop = 0f;
        bar.AnchorBottom = 0f;
        bar.OffsetLeft = 20;
        bar.OffsetRight = -20;
        bar.OffsetTop = 12;
        bar.OffsetBottom = 56;
        layer.AddChild(bar);

        var pill = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        pill.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(EntryBook.PaperLight, 0.90f),
            BorderColor = new Color("c9a97c"),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 18,
            CornerRadiusTopRight = 18,
            CornerRadiusBottomLeft = 18,
            CornerRadiusBottomRight = 18,
            ContentMarginLeft = 16,
            ContentMarginRight = 16,
            ContentMarginTop = 6,
            ContentMarginBottom = 6
        });
        _hintLabel = EntryBook.MakeLabel("离线演示准备中…", 15, EntryBook.Ink, EntryBook.BodyFont);
        pill.AddChild(_hintLabel);
        bar.AddChild(pill);

        var spacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        bar.AddChild(spacer);

        _launchBtn = new Button { Text = "模拟全员选完 · 热气球起飞！" };
        EntryBook.StyleCapsule(_launchBtn, EntryBook.CapsuleKind.Primary, 40, 16);
        _launchBtn.Pressed += TriggerTakeoff;
        bar.AddChild(_launchBtn);

        _replayBtn = new Button { Text = "重播选角流程" };
        EntryBook.StyleCapsule(_replayBtn, EntryBook.CapsuleKind.Warm, 40, 16);
        _replayBtn.Pressed += EnterSelectFlow;
        bar.AddChild(_replayBtn);
    }

    private sealed class PreviewTransport : IApiTransport
    {
        private RoomDetailDto _room = null!;

        public PreviewTransport() => ResetForSelect();

        public void ResetForSelect()
        {
            _room = new RoomDetailDto
            {
                RoomId = 10,
                RoomName = "小马镇周末局",
                OwnerUserId = 1,
                OwnerNickname = "小星",
                Status = "CHARACTER_SELECTING",
                CurrentPlayers = 4,
                MaxPlayers = 5,
                CharacterSelectionDeadline = DateTime.Now.AddSeconds(90).ToString("yyyy-MM-ddTHH:mm:ss.ffffff"),
                Members =
                [
                    new() { UserId = 1, Nickname = "小星", SeatNo = 1, MemberRole = "OWNER", ReadyStatus = "READY", SelectedCharacterId = null },
                    new() { UserId = 2, Nickname = "云卷", SeatNo = 2, MemberRole = "MEMBER", ReadyStatus = "READY", SelectedCharacterId = 102 },
                    new() { UserId = 3, Nickname = "风蹄", SeatNo = 3, MemberRole = "MEMBER", ReadyStatus = "READY", SelectedCharacterId = 109 },
                    new() { UserId = 4, Nickname = "莓露", SeatNo = 4, MemberRole = "MEMBER", ReadyStatus = "READY", SelectedCharacterId = null }
                ]
            };
        }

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

            return Task.FromResult(ApiResult<T>.Failure("离线演示模式", "PREVIEW", 404));
        }
    }
}
