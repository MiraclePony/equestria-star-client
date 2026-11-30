using System;
using System.Collections.Generic;
using System.Linq;
using EquestriaStar.Game.Map;
using Godot;

namespace EquestriaStar.UI;

/// <summary>
/// 选角完毕 → 热气球起飞入云 → 游戏加载等待 → 宣传片风格穿云降落棋盘的完整过场动画（约 8.5–9.5 秒，加载未完则在云海平滑巡航）：
/// 1) 起飞段（0.0–2.4s）：带着已挂角色卡立牌的折纸热气球从立体书中央升空，书页向下退去，阳光蓝天与第一批折纸云迎面展开；
/// 2) 云海加载巡航段（≥2.2s，实时等待 GameMapScene 加载完成）：热气球在暖阳折纸云海中悠然穿行，底部纸签展示加载进度；
/// 3) 穿云降落棋盘段（3.8s，复刻预热宣传片 v4 单峰钟形平滑曲线）：穿过云层进入真实 P9 3D 棋盘，折纸云向四周推开露出小马国大陆，
///    热气球降落到小马镇附近并配合丝滑环绕拉远，对齐正式正交棋盘镜头；
/// 4) 交接段（0.55s）：热气球优雅淡出、棋盘镜头与 HUD 平滑接管控制权，零残留清理临时节点。
/// 无头测试模式或 <see cref="Enabled"/> = false 时直接跳过，不干扰任何自动化测试。
/// </summary>
public partial class BalloonLoadingTransition : CanvasLayer
{
    public const float TakeoffDuration = 2.4f;
    public const float MinCruiseDuration = 2.2f;
    public const float CloudWipeDuration = 0.50f;
    public const float LandingDuration = 3.85f;
    public const float HandoffDuration = 0.55f;

    /// <summary>自动化测试或出图可关闭。</summary>
    public static bool Enabled { get; set; } = true;

    /// <summary>预览/出图调试事件：每个阶段切换时触发。</summary>
    public event Action? Finished;

    public enum Phase
    {
        Takeoff,
        CloudCruise,
        BoardLanding,
        Handoff,
        Done
    }

    private sealed class CloudItem
    {
        public Node3D Node = null!;
        public Vector3 Home;
        public float Phase;
        public float PushWeight;
        public float DriftSpeed;
    }

    private GameScreen? _gameScreen;
    private string _characterCode = "";
    private string _characterName = "";

    // 2D 覆层（多人联机加载过场纯净沉浸，不展示加载条与跳过按钮）
    private Control _root = null!;
    private TextureRect _oldShotOverlay = null!;
    private ColorRect _cloudWipeVeil = null!;

    // 独立 3D 书房起飞与云海巡航 SubViewport（100% 纯 3D 建模书房起飞 → 高空折纸云海）
    private SubViewportContainer _skyContainer = null!;
    private SubViewport _skyViewport = null!;
    private Node3D _skyWorld = null!;
    private Camera3D _skyCamera = null!;
    private CameraAttributesPractical _skyCameraDof = null!;
    private MeshInstance3D _skyDome = null!;
    private Node3D _skyBalloonAnchor = null!;
    private Node3D _skyBalloon = null!;
    private Node3D? _skyPassenger;
    private OmniLight3D? _skyBurner;
    private readonly List<CloudItem> _skyClouds = [];

    // 真实棋盘 3D 降落舞台（穿云降落阶段，直接挂在 GameMapScene 中并在结束时完全清理）
    private Node3D? _landingRig;
    private Camera3D? _landingCamera;
    private MeshInstance3D? _landingSkyDome;
    private Node3D? _landingBalloonAnchor;
    private Node3D? _landingBalloon;
    private Node3D? _landingPassenger;
    private readonly List<CloudItem> _landingClouds = [];
    private Vector3 _landPoint;
    private Vector3 _boardEndTarget;
    private float _boardEndYawDeg;
    private float _boardEndPitchDeg;
    private float _boardEndDist;
    private float _boardEndFov = 22f;
    private bool _mapControllerPaused;
    private bool _hudHiddenForLanding;

    private Phase _phase = Phase.Takeoff;
    private float _phaseTime;
    private float _totalTime;
    private bool _mapReady;
    private bool _abortedForError;

    public Phase CurrentPhase => _phase;
    public float PhaseTime => _phaseTime;

    public static bool CanPlay(Node node)
    {
        return Enabled
            && node.IsInsideTree()
            && !string.Equals(DisplayServer.GetName(), "headless", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>在 App 顶层启动热气球起飞与加载过场（吊篮内乘坐该角色的 3D 手工木雕模型）。</summary>
    public static BalloonLoadingTransition Play(
        Control host,
        GameScreen gameScreen,
        Texture2D? previousScreenShot,
        string characterCode,
        string characterName)
    {
        host.GetNodeOrNull<BalloonLoadingTransition>("BalloonLoadingTransition")?.ForceCleanupAndFree();

        var layer = new BalloonLoadingTransition
        {
            Name = "BalloonLoadingTransition",
            Layer = 45
        };
        layer._gameScreen = gameScreen;
        layer._characterCode = characterCode;
        layer._characterName = characterName;
        host.AddChild(layer);
        layer.InitializeVisuals(previousScreenShot);
        return layer;
    }

    /// <summary>供出图脚本强制推进到某个指定阶段与时刻并立刻刷新画面。</summary>
    public void ForceEvaluateStageForLookDev(Phase phase, float phaseTime)
    {
        if (phase == Phase.BoardLanding && _landingRig == null)
        {
            EnterBoardLandingPhase();
        }

        _phase = phase;
        _phaseTime = phaseTime;
        _totalTime = phaseTime + phase switch
        {
            Phase.Takeoff => 0f,
            Phase.CloudCruise => TakeoffDuration,
            Phase.BoardLanding => TakeoffDuration + MinCruiseDuration,
            _ => TakeoffDuration + MinCruiseDuration + LandingDuration
        };

        switch (_phase)
        {
            case Phase.Takeoff:
                _skyContainer.Visible = true;
                _skyContainer.Modulate = Colors.White;
                UpdateTakeoff(phaseTime);
                break;
            case Phase.CloudCruise:
                _skyContainer.Visible = true;
                _skyContainer.Modulate = Colors.White;
                _oldShotOverlay.Visible = false;
                UpdateCloudCruise(phaseTime);
                break;
            case Phase.BoardLanding:
                _oldShotOverlay.Visible = false;
                UpdateBoardLanding(phaseTime);
                break;
            case Phase.Handoff:
                _oldShotOverlay.Visible = false;
                UpdateHandoff(phaseTime);
                break;
        }
    }

    private void InitializeVisuals(Texture2D? previousScreenShot)
    {
        _root = new Control { Name = "TransitionRoot", MouseFilter = Control.MouseFilterEnum.Stop };
        _root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        // 1) 全屏纯 3D 书房起飞与云海巡航视口（与选角页共用同一个 c4_study_stage.glb 与机位，无缝升空入云！）
        _skyContainer = new SubViewportContainer
        {
            Name = "SkyViewportContainer",
            Stretch = true,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _skyContainer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(_skyContainer);

        _skyViewport = new SubViewport
        {
            Name = "SkySubViewport",
            TransparentBg = false,
            OwnWorld3D = true,
            Msaa3D = Viewport.Msaa.Msaa4X,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            HandleInputLocally = false
        };
        _skyContainer.AddChild(_skyViewport);

        BuildSkyWorld();

        // 3) 上一帧短瞬衔接淡出（0.35s 内平滑消融选角控件，零闪屏）
        _oldShotOverlay = new TextureRect
        {
            Name = "PreviousShotFade",
            Texture = previousScreenShot,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = previousScreenShot != null
        };
        _oldShotOverlay.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(_oldShotOverlay);

        // 4) 穿云柔和奶油白云雾帘（隐藏天空视口切换到真实棋盘的衔接点）
        _cloudWipeVeil = new ColorRect
        {
            Name = "CloudWipeVeil",
            Color = new Color(0.97f, 0.95f, 0.90f, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _cloudWipeVeil.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(_cloudWipeVeil);

        // 若 GameScreen 存在，先隐藏其默认 HUD 与旧版黑灰加载条，待降落交接时优雅显现。
        SuppressGameScreenOverlays(true);
        SetProcess(true);
        UpdateTakeoff(0f);
    }

    private void BuildSkyWorld()
    {
        _skyWorld = new Node3D { Name = "SkyWorld" };
        _skyViewport.AddChild(_skyWorld);

        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.ClearColor,
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color("f4e4cc"),
            AmbientLightEnergy = 0.44f,
            SsaoEnabled = true,
            SsaoRadius = 0.48f,
            SsaoIntensity = 1.20f,
            TonemapMode = Godot.Environment.ToneMapper.Filmic,
            TonemapExposure = 0.88f
        };
        _skyWorld.AddChild(new WorldEnvironment { Environment = env });

        var sun = new DirectionalLight3D
        {
            Name = "SkySun",
            LightColor = new Color("ffe5b8"),
            LightEnergy = 1.06f,
            ShadowEnabled = true,
            ShadowOpacity = 0.38f,
            ShadowBias = 0.04f,
            ShadowNormalBias = 1.8f,
            RotationDegrees = new Vector3(-42f, 26f, 0f)
        };
        _skyWorld.AddChild(sun);

        var bounce = new DirectionalLight3D
        {
            Name = "SkyFill",
            LightColor = new Color("d4e4f4"),
            LightEnergy = 0.32f,
            ShadowEnabled = false,
            RotationDegrees = new Vector3(-18f, -135f, 0f)
        };
        _skyWorld.AddChild(bounce);

        // 与选角页共用同一个纯 3D C4 小马书房与窗外小马国全景（零 AI 图，真 3D 连续升空！）
        var study3D = PapercraftBalloonKit.BuildC4StudyStage3D(sun.GlobalBasis.Z.Normalized(), out _skyDome);
        _skyWorld.AddChild(study3D);

        _skyCameraDof = PapercraftBalloonKit.BuildStudyDofAttributes(0.14f);
        _skyCamera = new Camera3D
        {
            Name = "SkyCamera",
            Fov = PapercraftBalloonKit.DioramaCameraFov,
            Near = 0.05f,
            Far = 800f,
            Attributes = _skyCameraDof
        };
        _skyWorld.AddChild(_skyCamera);
        _skyCamera.MakeCurrent();

        _skyBalloonAnchor = new Node3D { Name = "SkyBalloonAnchor" };
        _skyWorld.AddChild(_skyBalloonAnchor);

        _skyBalloon = PapercraftBalloonKit.BuildBalloon(CharacterRingStage.BalloonTargetHeight, out var metrics);
        _skyBalloonAnchor.AddChild(_skyBalloon);
        _skyBurner = _skyBalloon.GetNodeOrNull<OmniLight3D>("BurnerGlow");
        if (_skyBurner != null)
        {
            _skyBurner.LightEnergy = 2.4f;
        }

        _skyPassenger = PapercraftBalloonKit.MountCharacterInBalloon(_skyBalloon, metrics, _characterCode);

        // 折纸白云：起飞路径周边轻云 + 高空开阔云海（与相机和热气球保持舒适安全距，永不遮挡热气球主角）
        var rng = new RandomNumberGenerator { Seed = 20261129 };
        var cloudsRoot = new Node3D { Name = "SkyClouds" };
        _skyWorld.AddChild(cloudsRoot);
        var white = new Color("fffaf0");
        var shade = new Color("e7eef8");

        void AddCloud(Vector3 pos, float size, float driftSpeed)
        {
            var c = PapercraftBalloonKit.BuildPaperCloud(rng, size, rng.Randf() < 0.5f ? white : shade, white);
            c.Position = pos;
            c.Scale = new Vector3(rng.RandfRange(1.0f, 1.45f), rng.RandfRange(0.85f, 1.12f), 1f);
            c.RotationDegrees = new Vector3(0f, rng.RandfRange(0f, 360f), 0f);
            cloudsRoot.AddChild(c);
            _skyClouds.Add(new CloudItem
            {
                Node = c,
                Home = pos,
                Phase = rng.Randf() * Mathf.Tau,
                PushWeight = 1f,
                DriftSpeed = driftSpeed
            });
        }

        // 低空穿云层（位于书房拱窗外开阔高空 z = -18.5 附近，热气球飞出窗外后立刻穿云直上！）
        for (var i = 0; i < 16; i++)
        {
            var a = i / 16f * Mathf.Tau + rng.RandfRange(-0.18f, 0.18f);
            var r = rng.RandfRange(4.0f, 8.5f);
            AddCloud(new Vector3(MathF.Cos(a) * r, rng.RandfRange(6.8f, 10.8f), -18.5f + MathF.Sin(a) * r), rng.RandfRange(0.95f, 1.65f), rng.RandfRange(0.2f, 0.45f));
        }

        // 高空巡航云海（围绕巡航中心 z = -18.5，外圈避让相机轨道半径 5.8）
        for (var i = 0; i < 44; i++)
        {
            var a = rng.Randf() * Mathf.Tau;
            var r = rng.RandfRange(9.2f, 28f);
            var y = rng.RandfRange(10.8f, 17.5f);
            AddCloud(new Vector3(MathF.Cos(a) * r, y, -18.5f + MathF.Sin(a) * r), rng.RandfRange(1.2f, 2.9f), rng.RandfRange(0.35f, 0.85f));
        }

        // 气球下方的柔软白云底海（围绕巡航中心 z = -18.5）
        for (var i = 0; i < 20; i++)
        {
            var a = i / 20f * Mathf.Tau + rng.RandfRange(-0.2f, 0.2f);
            var r = rng.RandfRange(2.4f, 11.5f);
            AddCloud(new Vector3(MathF.Cos(a) * r, rng.RandfRange(9.2f, 11.4f), -18.5f + MathF.Sin(a) * r), rng.RandfRange(1.1f, 2.3f), rng.RandfRange(0.3f, 0.65f));
        }
    }

    public override void _Process(double delta)
    {
        if (_phase == Phase.Done)
        {
            return;
        }

        var dt = MathF.Min((float)delta, 0.05f);
        _phaseTime += dt;
        _totalTime += dt;

        PollGameMapReadiness();

        if (_abortedForError)
        {
            FinishImmediately();
            return;
        }

        switch (_phase)
        {
            case Phase.Takeoff:
                UpdateTakeoff(_phaseTime);
                if (_phaseTime >= TakeoffDuration)
                {
                    _phase = Phase.CloudCruise;
                    _phaseTime = 0f;
                }
                break;

            case Phase.CloudCruise:
                UpdateCloudCruise(_phaseTime);
                if (_mapReady && _phaseTime >= MinCruiseDuration)
                {
                    EnterBoardLandingPhase();
                }
                break;

            case Phase.BoardLanding:
                UpdateBoardLanding(_phaseTime);
                if (_phaseTime >= LandingDuration)
                {
                    _phase = Phase.Handoff;
                    _phaseTime = 0f;
                }
                break;

            case Phase.Handoff:
                UpdateHandoff(_phaseTime);
                if (_phaseTime >= HandoffDuration)
                {
                    FinishImmediately();
                }
                break;
        }
    }

    private void PollGameMapReadiness()
    {
        if (_gameScreen == null || !GodotObject.IsInstanceValid(_gameScreen))
        {
            return;
        }

        var map = _gameScreen.MapScene;
        if (map == null || !GodotObject.IsInstanceValid(map))
        {
            return;
        }

        if (map.ErrorVisible)
        {
            _abortedForError = true;
            return;
        }

        if (!_mapReady && !map.IsLoading && map.CellsById.Count > 0 && map.IsUsingStaticVisual)
        {
            _mapReady = true;
        }
    }

    // ───────────────────────────── Phase 1: Takeoff Directly Off the Flat 3D Book ─────────────────────────────

    private void UpdateTakeoff(float t)
    {
        var u = Math.Clamp(t / TakeoffDuration, 0f, 1f);
        var lift = PapercraftBalloonKit.SmootherStep(u);

        // 上一帧 UI 短瞬消融（0.32s 内淡出选角控件，零跳切衔接同一本平放立体书）
        if (_oldShotOverlay.Visible)
        {
            var fade = 1f - Math.Clamp(t / 0.32f, 0f, 1f);
            _oldShotOverlay.Modulate = new Color(1f, 1f, 1f, fade);
            if (fade <= 0.001f)
            {
                _oldShotOverlay.Visible = false;
            }
        }

        // 真实 3D 穿窗起飞轨迹：气球自平放书页中央的折纸底座直接离书升空，与相机共同严格从敞开拱窗正中央低空平顺穿出，
        // 飞出窗外后再顺滑拉升直冲高空阳光折纸云海（z=-18.5, y=13.4）！
        var startPosB = new Vector3(0f, CharacterRingStage.BalloonBaseY, CharacterRingStage.BalloonCenterZ);
        var windowMidB = new Vector3(0f, 0.85f, -13.5f);
        var endPosB = new Vector3(0f, 13.4f, -18.5f);
        var bPos = EvalQuadraticBezier(startPosB, windowMidB, endPosB, lift);
        _skyBalloonAnchor.Position = new Vector3(
            bPos.X + MathF.Sin(t * 1.1f) * 0.06f,
            bPos.Y,
            bPos.Z + MathF.Cos(t * 0.85f) * 0.05f);
        _skyBalloonAnchor.Rotation = new Vector3(
            MathF.Sin(t * 1.5f) * 0.03f,
            Mathf.Lerp(0.10f, 0.36f, lift),
            MathF.Sin(t * 1.25f) * 0.025f);

        AnimatePassengerIdle(_skyPassenger, _totalTime, lookDown: 0f);
        if (_skyBurner != null)
        {
            _skyBurner.LightEnergy = 2.6f + 0.4f * MathF.Sin(_totalTime * 12f);
        }

        // 随镜头穿出书房拱窗，柔和收起远景景深虚化，让窗外小马国与高空折纸云海渐次清晰绽放！
        var dofFade = 1f - PapercraftBalloonKit.SmootherStep(Math.Clamp((u - 0.18f) / 0.42f, 0f, 1f));
        _skyCameraDof.DofBlurAmount = 0.14f * dofFade;
        _skyCameraDof.DofBlurFarEnabled = dofFade > 0.01f;

        // 3D 相机沿严格验证无穿墙的贝塞尔曲线穿过拱窗中央（x≈-0.3, y≈3.5），窗框与纱帘自然掠过两侧！
        var startTarget = PapercraftBalloonKit.DioramaCameraTarget;
        var startCam = PapercraftBalloonKit.DioramaCameraPos;

        var endYaw = Mathf.DegToRad(24f);
        var endPitch = Mathf.DegToRad(4f);
        var endFwd = DirectionFromYawPitch(endYaw, endPitch);
        var endTarget = new Vector3(0f, 13.4f + 1.32f, -18.5f);
        var endCam = endTarget - endFwd * 5.8f;

        var camWindowMid = new Vector3(0f, 0.35f, -13.5f);
        var camPos = EvalQuadraticBezier(startCam, camWindowMid, endCam, lift);
        var trackBlend = PapercraftBalloonKit.EaseOutCubic(Math.Clamp(u / 0.32f, 0f, 1f));
        var camTarget = startTarget.Lerp(_skyBalloonAnchor.Position + new Vector3(0f, 1.28f, 0f), trackBlend);

        var fwd = (camTarget - camPos).Normalized();
        _skyCamera.GlobalTransform = new Transform3D(Basis.LookingAt(fwd, Vector3.Up), camPos);
        _skyCamera.Fov = Mathf.Lerp(PapercraftBalloonKit.DioramaCameraFov, 34f, lift);
        _skyDome.GlobalPosition = camPos;

        UpdateSkyClouds(_totalTime);
    }

    // ───────────────────────────── Phase 2: Cloud Sea Cruise ─────────────────────────────

    private void UpdateCloudCruise(float t)
    {
        _oldShotOverlay.Visible = false;
        _skyCameraDof.DofBlurFarEnabled = false;

        // 热气球在阳光云海里平稳悠然滑行，支持加载慢时无限自然循环
        var cruiseY = 13.4f + MathF.Sin(t * 1.15f) * 0.24f;
        _skyBalloonAnchor.Position = new Vector3(
            MathF.Sin(t * 0.65f) * 0.22f,
            cruiseY,
            -18.5f + MathF.Cos(t * 0.52f) * 0.15f);
        _skyBalloonAnchor.Rotation = new Vector3(
            MathF.Sin(t * 1.25f) * 0.032f,
            0.36f + MathF.Sin(t * 0.42f) * 0.24f,
            MathF.Sin(t * 1.05f + 0.7f) * 0.028f);

        AnimatePassengerIdle(_skyPassenger, _totalTime, lookDown: 0f);

        var yaw = Mathf.DegToRad(24f + t * 9.5f);
        var pitch = Mathf.DegToRad(4f - MathF.Sin(Math.Clamp(t / MinCruiseDuration, 0f, 1f) * Mathf.Pi * 0.5f) * 6f);
        var dist = 5.8f + MathF.Sin(t * 0.7f) * 0.20f;
        var target = _skyBalloonAnchor.Position + new Vector3(0f, 1.32f, 0f);
        var fwd = DirectionFromYawPitch(yaw, pitch);
        var camPos = target - fwd * dist;
        _skyCamera.GlobalTransform = new Transform3D(Basis.LookingAt(fwd, Vector3.Up), camPos);
        _skyCamera.Fov = 34f;
        _skyDome.GlobalPosition = camPos;

        UpdateSkyClouds(_totalTime);
    }

    // ───────────────────────────── Phase 3: Promo-style Board Landing ─────────────────────────────

    private void EnterBoardLandingPhase()
    {
        _phase = Phase.BoardLanding;
        _phaseTime = 0f;

        if (_gameScreen == null || !GodotObject.IsInstanceValid(_gameScreen) || _gameScreen.MapScene == null)
        {
            _phase = Phase.Handoff;
            return;
        }

        var map = _gameScreen.MapScene;
        if (map.CellsById.Count == 0 || !map.IsUsingStaticVisual)
        {
            _phase = Phase.Handoff;
            return;
        }

        BuildBoardLandingRig(map);
    }

    private void BuildBoardLandingRig(GameMapScene map)
    {
        CleanupLandingRig();

        var cells = map.CellsById.Values.ToArray();
        var boardCenter = Vector3.Zero;
        foreach (var c in cells)
        {
            boardCenter += c.GlobalPosition;
        }

        boardCenter /= Math.Max(1, cells.Length);
        boardCenter.Y = 0f;

        // 优先落在小马镇（A 区）最靠近地图中心的格子上，致敬预热宣传片降落点。
        var ponyvilleCell = cells
            .Where(c => string.Equals(c.Data?.BoardCode, "A", StringComparison.OrdinalIgnoreCase))
            .OrderBy(c => c.GlobalPosition.DistanceSquaredTo(boardCenter))
            .FirstOrDefault() ?? cells.OrderBy(c => c.GlobalPosition.DistanceSquaredTo(boardCenter)).First();

        _landPoint = new Vector3(ponyvilleCell.GlobalPosition.X, MathF.Max(0.16f, ponyvilleCell.Height), ponyvilleCell.GlobalPosition.Z);

        // 读取真实棋盘正交相机终帧构图，确保落地拉远结束时无缝衔接真实棋盘视角！
        var mapCam = map.CameraController.Camera;
        var endFwd = -mapCam.GlobalBasis.Z.Normalized();
        _boardEndYawDeg = Mathf.RadToDeg(MathF.Atan2(endFwd.X, -endFwd.Z));
        _boardEndPitchDeg = Mathf.RadToDeg(MathF.Asin(Math.Clamp(endFwd.Y, -0.99f, 0.99f)));
        _boardEndTarget = new Vector3(map.CameraController.Position.X, 0f, map.CameraController.Position.Z);
        var orthoSize = MathF.Max(6f, mapCam.Size);
        _boardEndFov = 22f;
        _boardEndDist = (orthoSize * 0.5f) / MathF.Tan(Mathf.DegToRad(_boardEndFov * 0.5f));

        // 暂停正式相机输入，避免过场期间误拖地图
        map.CameraController.SetProcess(false);
        map.CameraController.SetProcessInput(false);
        _mapControllerPaused = true;

        _landingRig = new Node3D { Name = "BalloonLandingRig" };
        map.AddChild(_landingRig);

        // 天空球（跟随临时透视相机，防止抬头/平视看到底色）
        var sunDir = new Vector3(0.45f, 0.72f, 0.52f).Normalized();
        var sceneSun = map.FindChildren("*", "DirectionalLight3D", true, false).OfType<DirectionalLight3D>().FirstOrDefault();
        if (sceneSun != null)
        {
            sunDir = sceneSun.GlobalBasis.Z.Normalized();
        }

        _landingSkyDome = PapercraftBalloonKit.BuildSkyDome(sunDir, 900f);
        _landingRig.AddChild(_landingSkyDome);

        _landingCamera = new Camera3D
        {
            Name = "BalloonLandingCamera",
            Projection = Camera3D.ProjectionType.Perspective,
            Fov = 34f,
            Near = 0.05f,
            Far = 2000f
        };
        _landingRig.AddChild(_landingCamera);
        _landingCamera.MakeCurrent();

        // 真实棋盘尺度下的折纸热气球 + 吊篮内的 3D 手工木雕小马角色模型
        _landingBalloonAnchor = new Node3D { Name = "LandingBalloonAnchor" };
        _landingRig.AddChild(_landingBalloonAnchor);
        _landingBalloon = PapercraftBalloonKit.BuildBalloon(1.55f, out var bMetrics);
        _landingBalloonAnchor.AddChild(_landingBalloon);
        _landingPassenger = PapercraftBalloonKit.MountCharacterInBalloon(_landingBalloon, bMetrics, _characterCode);

        // 宣传片风格环绕云海：随气球穿过云层后如舞台纸板般向四周滑开，露出整张小马国棋盘！
        var cloudsRoot = new Node3D { Name = "LandingPaperClouds" };
        _landingRig.AddChild(cloudsRoot);
        var rng = new RandomNumberGenerator { Seed = 7 };
        var white = new Color("fffcf6");
        var shade = new Color("f3f5fc");
        var cloudY = _landPoint.Y + 4.4f;
        var landXZ = new Vector3(_landPoint.X, 0f, _landPoint.Z);

        void AddLandingCloud(Vector3 pos, float size, float pushWeight)
        {
            var c = PapercraftBalloonKit.BuildPaperCloud(rng, size, rng.Randf() < 0.5f ? white : shade, white);
            c.Position = pos;
            c.Scale = new Vector3(rng.RandfRange(1.0f, 1.45f), rng.RandfRange(0.85f, 1.1f), 1f);
            c.RotationDegrees = new Vector3(0f, rng.RandfRange(0f, 360f), 0f);
            cloudsRoot.AddChild(c);
            _landingClouds.Add(new CloudItem
            {
                Node = c,
                Home = pos,
                Phase = rng.Randf() * Mathf.Tau,
                PushWeight = pushWeight,
                DriftSpeed = rng.RandfRange(0.2f, 0.4f)
            });
        }

        // 路径附近的几朵近云
        for (var i = 0; i < 6; i++)
        {
            var a = i * 1.08f + rng.RandfRange(-0.2f, 0.2f);
            var r = rng.RandfRange(0.9f, 2.2f);
            AddLandingCloud(landXZ + new Vector3(MathF.Cos(a) * r, cloudY + rng.RandfRange(-0.35f, 0.35f), MathF.Sin(a) * r), rng.RandfRange(0.75f, 1.1f), 1.0f);
        }

        // 中圈云海
        for (var i = 0; i < 42; i++)
        {
            var a = rng.Randf() * Mathf.Tau;
            var r = MathF.Sqrt(rng.Randf()) * 12.5f + 3.6f;
            AddLandingCloud(landXZ + new Vector3(MathF.Cos(a) * r, cloudY + rng.RandfRange(-0.55f, 0.45f), MathF.Sin(a) * r), rng.RandfRange(0.95f, 2.3f), 1.15f);
        }

        // 远景云墙
        for (var i = 0; i < 20; i++)
        {
            var a = i / 20f * Mathf.Tau + rng.RandfRange(-0.12f, 0.12f);
            var r = rng.RandfRange(16f, 26f);
            AddLandingCloud(landXZ + new Vector3(MathF.Cos(a) * r, cloudY + 0.9f + rng.RandfRange(-0.5f, 0.8f), MathF.Sin(a) * r), rng.RandfRange(2.1f, 3.4f), 1.45f);
        }
    }

    private void UpdateBoardLanding(float t)
    {
        if (_landingRig == null || _landingCamera == null || _landingBalloonAnchor == null || _landingBalloon == null)
        {
            return;
        }

        // 前 0.50s 内通过柔和穿云雾帘把 SkyViewport 切到真实 3D 棋盘世界，无任何生硬跳切。
        var wipeU = Math.Clamp(t / CloudWipeDuration, 0f, 1f);
        if (wipeU < 1f)
        {
            // 雾帘先亮后淡（峰值 0.65，轻柔穿过云雾的感觉）
            var veilAlpha = MathF.Sin(wipeU * Mathf.Pi) * 0.62f;
            _cloudWipeVeil.Color = new Color(0.98f, 0.96f, 0.91f, veilAlpha);
            var skyAlpha = 1f - PapercraftBalloonKit.SmootherStep(Math.Clamp(wipeU / 0.55f, 0f, 1f));
            _skyContainer.Modulate = new Color(1f, 1f, 1f, skyAlpha);
            _skyContainer.Visible = skyAlpha > 0.002f;
        }
        else
        {
            _cloudWipeVeil.Color = new Color(0.98f, 0.96f, 0.91f, 0f);
            _skyContainer.Visible = false;
        }

        // 单峰钟形平滑曲线（直接沿用预热宣传片 v4 的运镜数学原理！）
        var landEnd = LandingDuration * 0.68f;   // ~2.62s 轻柔触地
        var moveEnd = LandingDuration * 0.94f;   // ~3.62s 相机拉远停稳在全图，留短暂余韵
        var pullStart = landEnd - 0.55f;         // 落地前提前起拉远，绝不死停再起步

        var descentU = Math.Clamp(t / landEnd, 0f, 1f);
        var descentEase = PapercraftBalloonKit.SmootherStep(MathF.Pow(descentU, 1.15f));
        var startHeight = 7.4f;
        var bY = _landPoint.Y + startHeight * (1f - descentEase);

        var orbitU = PapercraftBalloonKit.SmootherStep(Math.Clamp(t / moveEnd, 0f, 1f));
        var pullU = PapercraftBalloonKit.SmootherStep(Math.Clamp((t - pullStart) / (moveEnd - pullStart), 0f, 1f));
        var cloudPush = PapercraftBalloonKit.SmootherStep(Math.Clamp((t - 0.85f) / (moveEnd - 0.85f), 0f, 1f));

        // 气球下降、随风轻摇、落地瞬间可爱纸艺微压弹
        var sway = 1f - PapercraftBalloonKit.SmootherStep(Math.Clamp((t - (landEnd - 0.7f)) / 0.8f, 0f, 1f));
        var landedU = Math.Clamp((t - landEnd) / 0.45f, 0f, 1f);
        var squash = landedU > 0f && landedU < 1f ? MathF.Sin(landedU * Mathf.Pi) * 0.06f * (1f - landedU) : 0f;

        var yawDeg = _boardEndYawDeg + 132f * (1f - orbitU);
        _landingBalloonAnchor.Position = new Vector3(
            _landPoint.X + MathF.Sin(t * 1.0f) * 0.06f * sway,
            bY,
            _landPoint.Z + MathF.Cos(t * 0.8f) * 0.05f * sway);
        _landingBalloonAnchor.Rotation = new Vector3(
            MathF.Sin(t * 1.4f) * 0.035f * sway,
            Mathf.DegToRad(-yawDeg + 20f),
            MathF.Sin(t * 1.1f + 0.8f) * 0.03f * sway);
        _landingBalloon.Scale = new Vector3(1f + squash * 0.45f, 1f - squash, 1f + squash * 0.45f);
        AnimatePassengerIdle(_landingPassenger, _totalTime, lookDown: 1f - landedU);

        // 云朵随穿云向四周优雅推开
        foreach (var c in _landingClouds)
        {
            var away = new Vector3(c.Home.X - _landPoint.X, 0f, c.Home.Z - _landPoint.Z);
            var dir = away.LengthSquared() > 0.01f ? away.Normalized() : Vector3.Right;
            var drift = new Vector3(MathF.Sin(_totalTime * 0.28f + c.Phase) * 0.12f, MathF.Sin(_totalTime * 0.42f + c.Phase) * 0.05f, 0f);
            c.Node.Position = c.Home + drift + dir * (cloudPush * c.PushWeight * 25f) + Vector3.Up * (cloudPush * c.PushWeight * 2.4f);
        }

        // 相机丝滑环绕俯视 + 拉远至正式棋盘终帧
        var pitchDeg = Mathf.Lerp(-18f, _boardEndPitchDeg, PapercraftBalloonKit.SmootherStep(Math.Clamp(t / (moveEnd * 0.85f), 0f, 1f)));
        var dist = Mathf.Lerp(4.4f, _boardEndDist, pullU);
        var fov = Mathf.Lerp(34f, _boardEndFov, pullU);
        var balloonFocus = new Vector3(_landPoint.X, bY + 0.82f, _landPoint.Z);
        var target = balloonFocus.Lerp(_boardEndTarget, pullU);

        var fwd = DirectionFromYawPitch(Mathf.DegToRad(yawDeg), Mathf.DegToRad(pitchDeg));
        var camPos = target - fwd * dist;
        _landingCamera.GlobalTransform = new Transform3D(Basis.LookingAt(fwd, Vector3.Up), camPos);
        _landingCamera.Fov = fov;
        if (_landingSkyDome != null)
        {
            _landingSkyDome.GlobalPosition = camPos;
        }
    }

    // ───────────────────────────── Phase 4: Seamless Handoff ─────────────────────────────

    private void UpdateHandoff(float t)
    {
        var u = PapercraftBalloonKit.SmootherStep(Math.Clamp(t / HandoffDuration, 0f, 1f));

        // 热气球优雅缩小收起，同时切回正式正交棋盘相机并柔光显现 HUD
        if (_landingBalloonAnchor != null && GodotObject.IsInstanceValid(_landingBalloonAnchor))
        {
            var s = MathF.Max(0.001f, 1f - u);
            _landingBalloonAnchor.Scale = Vector3.One * s;
            _landingBalloonAnchor.Position += new Vector3(0f, 0.015f, 0f);
        }

        // 中点切换至真实棋盘正交相机，配合一层极淡暖雾柔化透视→正交过渡
        var veil = MathF.Sin(u * Mathf.Pi) * 0.24f;
        _cloudWipeVeil.Color = new Color(0.98f, 0.96f, 0.91f, veil);
        if (u >= 0.45f && _gameScreen != null && GodotObject.IsInstanceValid(_gameScreen))
        {
            var map = _gameScreen.MapScene;
            if (map != null && GodotObject.IsInstanceValid(map))
            {
                map.CameraController.Camera.MakeCurrent();
            }

            if (_hudHiddenForLanding)
            {
                SuppressGameScreenOverlays(false);
            }
        }
    }

    private void UpdateSkyClouds(float time)
    {
        foreach (var c in _skyClouds)
        {
            var dx = MathF.Sin(time * 0.24f * c.DriftSpeed + c.Phase) * 0.45f;
            var dy = MathF.Sin(time * 0.36f + c.Phase) * 0.12f;
            var dz = MathF.Cos(time * 0.20f * c.DriftSpeed + c.Phase) * 0.35f;
            c.Node.Position = c.Home + new Vector3(dx, dy, dz);
        }
    }

    private static void AnimatePassengerIdle(Node3D? passenger, float t, float lookDown)
    {
        if (passenger == null || !GodotObject.IsInstanceValid(passenger))
        {
            return;
        }

        // 下降途中略微前倾低头俯瞰下方小马国棋盘，致敬预热宣传片里的小马动作。
        passenger.Rotation = new Vector3(
            0.05f + lookDown * 0.16f + MathF.Sin(t * 2.1f) * 0.03f,
            MathF.Sin(t * 1.15f) * 0.22f * (1f - lookDown * 0.5f),
            MathF.Sin(t * 1.8f + 0.6f) * 0.03f);
    }

    private static Vector3 EvalQuadraticBezier(Vector3 p0, Vector3 p1, Vector3 p2, float t)
    {
        var inv = 1f - t;
        return inv * inv * p0 + 2f * inv * t * p1 + t * t * p2;
    }

    private static Vector3 DirectionFromYawPitch(float yawRad, float pitchRad)
    {
        return new Vector3(
            MathF.Cos(pitchRad) * MathF.Sin(yawRad),
            MathF.Sin(pitchRad),
            -MathF.Cos(pitchRad) * MathF.Cos(yawRad)).Normalized();
    }

    private void SuppressGameScreenOverlays(bool hide)
    {
        if (_gameScreen == null || !GodotObject.IsInstanceValid(_gameScreen))
        {
            return;
        }

        if (_gameScreen.Hud != null && GodotObject.IsInstanceValid(_gameScreen.Hud))
        {
            _gameScreen.Hud.Visible = !hide;
        }

        if (_gameScreen.GetNodeOrNull<CanvasLayer>("StatusLayer") is { } statusLayer)
        {
            statusLayer.Visible = !hide;
        }

        if (_gameScreen.MapScene?.GetNodeOrNull<Control>("CanvasLayer/LoadingState") is { } mapLoad && hide)
        {
            mapLoad.Visible = false;
        }

        _hudHiddenForLanding = hide;
    }

    private void FinishImmediately()
    {
        if (_phase == Phase.Done)
        {
            return;
        }

        _phase = Phase.Done;
        SetProcess(false);
        RestoreGameScreenControl();
        CleanupLandingRig();
        Finished?.Invoke();
        QueueFree();
    }

    public void ForceCleanupAndFree()
    {
        RestoreGameScreenControl();
        CleanupLandingRig();
        QueueFree();
    }

    private void RestoreGameScreenControl()
    {
        if (_gameScreen != null && GodotObject.IsInstanceValid(_gameScreen))
        {
            if (_hudHiddenForLanding)
            {
                SuppressGameScreenOverlays(false);
            }

            var map = _gameScreen.MapScene;
            if (map != null && GodotObject.IsInstanceValid(map) && _mapControllerPaused)
            {
                map.CameraController.Camera.MakeCurrent();
                map.CameraController.SetProcess(true);
                map.CameraController.SetProcessInput(true);
                _mapControllerPaused = false;
            }
        }
    }

    private void CleanupLandingRig()
    {
        _landingClouds.Clear();
        if (_landingRig != null && GodotObject.IsInstanceValid(_landingRig))
        {
            _landingRig.QueueFree();
        }

        _landingRig = null;
        _landingCamera = null;
        _landingSkyDome = null;
        _landingBalloonAnchor = null;
        _landingBalloon = null;
        _landingPassenger = null;
    }

    public override void _ExitTree()
    {
        RestoreGameScreenControl();
        CleanupLandingRig();
    }
}
