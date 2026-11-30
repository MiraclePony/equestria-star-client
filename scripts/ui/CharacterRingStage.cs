using System;
using System.Collections.Generic;
using EquestriaStar.State;
using Godot;

namespace EquestriaStar.UI;

/// <summary>
/// 选角页全屏 3D 立体书桌面舞台：
/// 1) 平放立体书与暖阳远景：精装立体书平摊在暖蜂蜜木桌上，后方是低饱和阳光折纸丘陵、松林、白云与蓝天；
/// 2) 立起入场：镜头从俯视书页顺滑压低至 3/4 桌面视角，热气球从书脊中央升起，11 张 3D 角色卡从平躺书页翻身立起围成大圆环；
/// 3) 交互与悬停检视：支持拖拽 / 滚轮 / 点击选角旋转圆环；鼠标移到任意角色卡上会轻微抬起高亮，并触发高清卡面与技能介绍面板；
/// 4) 确认落座：点击确定后选中卡飞入吊篮化为对应角色的 3D 手工木雕小马站在热气球内预热，准备直接从平放书本上方起飞入云！
/// </summary>
public partial class CharacterRingStage : Control
{
    public const float RingRadiusX = 3.25f;
    public const float RingRadiusZ = 1.98f;
    public const float RingCenterZ = -0.45f;
    public const float CardWidth = 1.13f;
    public const float CardHeight = 1.78f;
    public const float CardThickness = 0.044f;
    public const float BalloonTargetHeight = 2.15f;
    public const float BalloonBaseY = -0.032f;
    public const float BalloonCenterZ = -0.58f;

    public static bool Enabled { get; set; } = true;
    public static float? ForcedIntroTime { get; set; }
    public static float? ForcedIdleClock { get; set; }
    public static float? ForcedMountProgress { get; set; }
    public static int? ForcedHoverIndex { get; set; }

    public event Action<int>? CardSelectedByUser;
    public event Action<int>? WheelStepped;
    public event Action<int>? CardHoveredChanged;
    /// <summary>入场“书本从俯视放平到桌面”运镜进度（0=纯俯视贴合翻页，1=已落定至 3/4 书房视角），供选角页 2D 浮签优雅渐入。</summary>
    public event Action<float>? IntroRevealProgressChanged;

    private sealed class RingCardSlot
    {
        public int Index;
        public CharacterCardOption Option = new();
        public Texture2D? FrontTexture;
        public Node3D Root = null!;
        public ShaderMaterial FrontMaterial = null!;
        public bool Occupied;
        public float LaunchDelay;
        public float HoverBlend;
        public bool DetachedForBalloon;
        public Vector3 DetachStartPos;
        public Vector3 DetachStartRot;
        public Vector3 DetachStartScale = Vector3.One;
    }

    private SubViewportContainer _viewportContainer = null!;
    private SubViewport _viewport = null!;
    private Node3D _worldRoot = null!;
    private Camera3D _camera = null!;
    private MeshInstance3D _skyDome = null!;
    private Node3D _balloonAnchor = null!;
    private Node3D _balloon = null!;
    private PapercraftBalloonKit.BalloonMetrics _balloonMetrics;
    private OmniLight3D? _burnerGlow;
    private Node3D? _balloonPassenger;
    private Node3D _cardsRoot = null!;
    private readonly List<RingCardSlot> _slots = [];

    private int _selectedIndex;
    private int _hoveredIndex = -1;
    private float _currentRingAngle;
    private float _targetRingAngle;
    private float _introElapsed;
    private float _introWaitDelay;
    private float _idleClock;
    private bool _introPlaying;
    private bool _cardsBuilt;
    private bool _locked;

    // 拖拽旋转交互
    private bool _dragging;
    private bool _dragMoved;
    private float _dragStartX;
    private float _dragStartAngle;
    private Vector2 _pressPos;

    // 确认落座预热状态
    private int _confirmedIndex = -1;
    private string _confirmedCharacterCode = "";
    private string _confirmedCharacterName = "";
    private float _mountProgress;
    private bool _mounting;
    private bool _mounted;

    public string ConfirmedCharacterCode => _confirmedCharacterCode;
    public string ConfirmedCharacterName => _confirmedCharacterName;
    public int HoveredIndex => _hoveredIndex;
    public bool IsConfirmedMounted => _mounted || _mounting;

    public static bool CanRun(Node node)
    {
        return Enabled
            && node.IsInsideTree()
            && !string.Equals(DisplayServer.GetName(), "headless", StringComparison.OrdinalIgnoreCase);
    }

    public override void _Ready()
    {
        Name = "CharacterRingStage";
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        BuildSubViewportWorld();
        SetProcess(true);
    }

    private void BuildSubViewportWorld()
    {
        // 全屏纯 3D 视口：Blender 精建的 C4 小马主题书房、平放精装立体书、窗外柔焦小马国、11 张 3D 角色卡与折纸热气球同处同一真实 3D 世界！
        _viewportContainer = new SubViewportContainer
        {
            Name = "RingViewportContainer",
            Stretch = true,
            MouseFilter = MouseFilterEnum.Ignore
        };
        AddChild(_viewportContainer);
        _viewportContainer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        _viewport = new SubViewport
        {
            Name = "RingSubViewport",
            TransparentBg = false,
            OwnWorld3D = true,
            Msaa3D = Viewport.Msaa.Msaa4X,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            HandleInputLocally = false
        };
        _viewportContainer.AddChild(_viewport);

        _worldRoot = new Node3D { Name = "StageWorld" };
        _viewport.AddChild(_worldRoot);

        // 克制午后暖阳布光 + 柔和 SSAO 环境遮蔽：让书页折痕、茅草小屋、灯笼、角色卡与木雕小马拥有真实绘本微缩体积感！
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.ClearColor,
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color("f4e4cc"),
            AmbientLightEnergy = 0.42f,
            SsaoEnabled = true,
            SsaoRadius = 0.48f,
            SsaoIntensity = 1.25f,
            TonemapMode = Godot.Environment.ToneMapper.Filmic,
            TonemapExposure = 0.87f
        };
        _worldRoot.AddChild(new WorldEnvironment { Environment = env });

        var sun = new DirectionalLight3D
        {
            Name = "WarmSun",
            LightColor = new Color("ffe5b8"),
            LightEnergy = 1.04f,
            ShadowEnabled = true,
            ShadowOpacity = 0.40f,
            ShadowBias = 0.04f,
            ShadowNormalBias = 1.8f,
            RotationDegrees = new Vector3(-42f, 26f, 0f)
        };
        _worldRoot.AddChild(sun);

        var fill = new DirectionalLight3D
        {
            Name = "CoolFill",
            LightColor = new Color("d4e4f4"),
            LightEnergy = 0.32f,
            ShadowEnabled = false,
            RotationDegrees = new Vector3(-18f, -135f, 0f)
        };
        _worldRoot.AddChild(fill);

        var rim = new DirectionalLight3D
        {
            Name = "WarmRim",
            LightColor = new Color("ffdfa8"),
            LightEnergy = 0.20f,
            ShadowEnabled = false,
            RotationDegrees = new Vector3(12f, 175f, 0f)
        };
        _worldRoot.AddChild(rim);

        // 挂载纯 3D C4 小马书房与窗外小马国全景（含天空球与右侧纸灯笼暖光）
        var study3D = PapercraftBalloonKit.BuildC4StudyStage3D(sun.GlobalBasis.Z.Normalized(), out _skyDome);
        _worldRoot.AddChild(study3D);

        // 开启真实远景物理景深虚化（前景立体书与卡环锐利，窗外小马国自然柔焦不抢主角！）
        _camera = new Camera3D
        {
            Name = "RingCamera",
            Fov = PapercraftBalloonKit.DioramaCameraFov,
            Near = 0.05f,
            Far = 600f,
            Attributes = PapercraftBalloonKit.BuildStudyDofAttributes(0.14f)
        };
        _worldRoot.AddChild(_camera);
        _camera.MakeCurrent();

        _balloonAnchor = new Node3D { Name = "BalloonAnchor", Position = new Vector3(0f, BalloonBaseY, BalloonCenterZ) };
        _worldRoot.AddChild(_balloonAnchor);

        _balloon = PapercraftBalloonKit.BuildBalloon(BalloonTargetHeight, out _balloonMetrics);
        _balloonAnchor.AddChild(_balloon);
        _burnerGlow = _balloon.GetNodeOrNull<OmniLight3D>("BurnerGlow");

        _cardsRoot = new Node3D { Name = "CardsRing" };
        _worldRoot.AddChild(_cardsRoot);
    }

    public void SetOptions(IReadOnlyList<CharacterCardOption> options, int initialIndex, bool playIntro = true, float introDelay = 0f)
    {
        foreach (var slot in _slots)
        {
            slot.Root.QueueFree();
        }

        _slots.Clear();
        ClearPassenger();
        _confirmedIndex = -1;
        _confirmedCharacterCode = "";
        _confirmedCharacterName = "";
        _mounting = false;
        _mounted = false;
        _mountProgress = 0f;
        UpdateHoveredIndex(-1);

        var backTex = PapercraftBalloonKit.LoadCardBack();
        var count = options.Count;
        for (var i = 0; i < count; i++)
        {
            var option = options[i];
            var frontTex = ResourceLoader.Exists(option.AssetPath) ? GD.Load<Texture2D>(option.AssetPath) : backTex;
            var cardNode = PapercraftBalloonKit.BuildCardNode(
                frontTex,
                backTex,
                CardWidth,
                CardHeight,
                CardThickness,
                out var frontMat);
            cardNode.Name = $"RingCard_{i:00}";
            _cardsRoot.AddChild(cardNode);

            _slots.Add(new RingCardSlot
            {
                Index = i,
                Option = option,
                FrontTexture = frontTex,
                Root = cardNode,
                FrontMaterial = frontMat,
                LaunchDelay = 0.42f + i * 0.052f
            });
        }

        _cardsBuilt = count > 0;
        _selectedIndex = Math.Clamp(initialIndex, 0, Math.Max(0, count - 1));
        _targetRingAngle = AngleForIndex(_selectedIndex);
        _currentRingAngle = _targetRingAngle;

        _introWaitDelay = MathF.Max(0f, introDelay);
        _introElapsed = playIntro ? 0f : 10f;
        _introPlaying = playIntro;

        UpdateSceneImmediate(0f);
    }

    public void SetSelectedIndex(int index, bool animate)
    {
        if (!_cardsBuilt)
        {
            return;
        }

        _selectedIndex = Math.Clamp(index, 0, _slots.Count - 1);
        var desired = AngleForIndex(_selectedIndex);
        _targetRingAngle = _currentRingAngle + ShortestAngleDelta(_currentRingAngle, desired);
        if (!animate)
        {
            _currentRingAngle = _targetRingAngle;
            UpdateSceneImmediate(0f);
        }
    }

    public void SetOccupied(int index, bool occupied)
    {
        if (index < 0 || index >= _slots.Count)
        {
            return;
        }

        _slots[index].Occupied = occupied;
        _slots[index].FrontMaterial.SetShaderParameter("grayscale", occupied ? 1f : 0f);
    }

    public void SetLocked(bool locked)
    {
        _locked = locked;
        if (locked)
        {
            _dragging = false;
        }
    }

    /// <summary>
    /// 玩家点击确认后：选中角色卡飞入吊篮并化为 3D 手工木雕小马站在热气球里，热气球升起预热等待起飞！
    /// </summary>
    public void TriggerConfirmMount(int cardIndex)
    {
        if (!_cardsBuilt || cardIndex < 0 || cardIndex >= _slots.Count)
        {
            return;
        }

        if (_confirmedIndex == cardIndex && (_mounting || _mounted))
        {
            return;
        }

        foreach (var s in _slots)
        {
            s.DetachedForBalloon = false;
            s.Root.Visible = true;
        }

        ClearPassenger();

        _confirmedIndex = cardIndex;
        var slot = _slots[cardIndex];
        _confirmedCharacterCode = slot.Option.Code;
        _confirmedCharacterName = slot.Option.Name;
        slot.DetachedForBalloon = true;
        slot.DetachStartPos = slot.Root.Position;
        slot.DetachStartRot = slot.Root.Rotation;
        slot.DetachStartScale = slot.Root.Scale;
        _mountProgress = 0f;
        _mounting = true;
        _mounted = false;
        UpdateHoveredIndex(-1);
        SetSelectedIndex(cardIndex, true);
    }

    public void ForceEvaluateForLookDev()
    {
        if (ForcedHoverIndex.HasValue)
        {
            UpdateHoveredIndex(ForcedHoverIndex.Value);
        }

        UpdateSceneImmediate(0.1f);
    }

    public override void _Process(double delta)
    {
        var dt = (float)delta;
        if (ForcedIdleClock.HasValue)
        {
            _idleClock = ForcedIdleClock.Value;
        }
        else
        {
            _idleClock += dt;
        }

        if (ForcedIntroTime.HasValue)
        {
            _introElapsed = ForcedIntroTime.Value;
            _introWaitDelay = 0f;
            _introPlaying = true;
        }
        else if (_introPlaying)
        {
            _introElapsed += dt;
        }

        if (ForcedHoverIndex.HasValue)
        {
            UpdateHoveredIndex(ForcedHoverIndex.Value);
        }

        if (!_dragging)
        {
            var smooth = 1f - MathF.Exp(-10.5f * dt);
            _currentRingAngle = Mathf.Lerp(_currentRingAngle, _targetRingAngle, smooth);
            if (MathF.Abs(_currentRingAngle - _targetRingAngle) < 0.0008f)
            {
                _currentRingAngle = _targetRingAngle;
            }
        }

        if (ForcedMountProgress.HasValue && _confirmedIndex >= 0)
        {
            _mountProgress = Math.Clamp(ForcedMountProgress.Value, 0f, 1f);
            _mounting = _mountProgress < 1f;
            _mounted = _mountProgress >= 1f;
            if (_mounted && _balloonPassenger == null)
            {
                AttachPassengerPiece();
            }
        }
        else if (_mounting)
        {
            _mountProgress = Math.Clamp(_mountProgress + dt / 0.78f, 0f, 1f);
            if (_mountProgress >= 1f)
            {
                _mounting = false;
                _mounted = true;
                AttachPassengerPiece();
            }
        }

        UpdateSceneImmediate(dt);
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (!_cardsBuilt)
        {
            return;
        }

        if (@event is InputEventMouseMotion hoverMotion && !_dragging)
        {
            if (!ForcedHoverIndex.HasValue)
            {
                var hit = PickCardAtViewportPoint(hoverMotion.Position);
                UpdateHoveredIndex(hit);
                MouseDefaultCursorShape = hit >= 0 ? CursorShape.PointingHand : CursorShape.Arrow;
            }
        }

        if (_locked)
        {
            return;
        }

        if (@event is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed)
            {
                WheelStepped?.Invoke(-1);
                AcceptEvent();
                return;
            }

            if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed)
            {
                WheelStepped?.Invoke(1);
                AcceptEvent();
                return;
            }

            if (mb.ButtonIndex == MouseButton.Left)
            {
                if (mb.Pressed)
                {
                    _dragging = true;
                    _dragMoved = false;
                    _dragStartX = mb.Position.X;
                    _dragStartAngle = _currentRingAngle;
                    _pressPos = mb.Position;
                    AcceptEvent();
                }
                else if (_dragging)
                {
                    _dragging = false;
                    if (_dragMoved)
                    {
                        var nearest = NearestIndexForAngle(_currentRingAngle);
                        CardSelectedByUser?.Invoke(nearest);
                    }
                    else
                    {
                        var hit = PickCardAtViewportPoint(mb.Position);
                        if (hit >= 0)
                        {
                            CardSelectedByUser?.Invoke(hit);
                        }
                    }

                    AcceptEvent();
                }
            }
        }
        else if (@event is InputEventMouseMotion mm && _dragging)
        {
            var dx = mm.Position.X - _dragStartX;
            if (MathF.Abs(dx) > 6f || mm.Position.DistanceTo(_pressPos) > 8f)
            {
                _dragMoved = true;
                UpdateHoveredIndex(-1);
            }

            _currentRingAngle = _dragStartAngle + dx * 0.0052f;
            _targetRingAngle = _currentRingAngle;
            AcceptEvent();
        }
    }

    public override void _Notification(int what)
    {
        if (what == (int)NotificationMouseExit && !ForcedHoverIndex.HasValue)
        {
            UpdateHoveredIndex(-1);
        }
    }

    private void UpdateHoveredIndex(int next)
    {
        var clamped = next >= 0 && next < _slots.Count && !_slots[next].DetachedForBalloon ? next : -1;
        if (_hoveredIndex == clamped)
        {
            return;
        }

        _hoveredIndex = clamped;
        CardHoveredChanged?.Invoke(_hoveredIndex);
    }

    private void UpdateSceneImmediate(float dt)
    {
        if (!IsNodeReady())
        {
            return;
        }

        var t = _idleClock;
        var introT = MathF.Max(0f, _introElapsed - _introWaitDelay);

        // 1) 无缝“翻页 → 书本放平到桌面”球面圆弧运镜：
        //    - introT == 0（翻页进行期间）：相机保持正俯视机位（距书面约 9.8m），3D 精装摊开书本精确铺满 1920×1080 舞台，
        //      与房间页 2D 翻页动画（PageTurn）逐像素自然衔接，绝无跳切！
        //    - introT ∈ [0, 1.32s]：相机沿等半径球面摇臂圆弧从 87° 俯视顺滑落低至 15° 书房 3/4 视角，仿佛读者把刚翻开的书缓缓放平到暖胡桃木书桌上，
        //      依次露出窗边花瓶、发光灯笼、拱形木窗与窗外柔焦小马国！
        var camIntro = PapercraftBalloonKit.SmootherStep(Math.Clamp(introT / 1.32f, 0f, 1f));
        var overheadTarget = new Vector3(0f, -0.05f, -0.35f);
        var camTarget = overheadTarget.Lerp(PapercraftBalloonKit.DioramaCameraTarget, camIntro);

        // 计算终帧相对目标点的球面仰角与半径，沿平滑球面圆弧下摆（不近缩也不远退）
        var endOffset = PapercraftBalloonKit.DioramaCameraPos - PapercraftBalloonKit.DioramaCameraTarget;
        var endRadius = endOffset.Length();
        var endElev = MathF.Asin(Math.Clamp(endOffset.Y / MathF.Max(0.01f, endRadius), -0.99f, 0.99f));
        var startElev = Mathf.DegToRad(87.3f);
        var startRadius = 9.82f;

        var elev = Mathf.Lerp(startElev, endElev, camIntro);
        var radius = Mathf.Lerp(startRadius, endRadius, camIntro);
        var camPos = camTarget + new Vector3(
            MathF.Sin(t * 0.36f) * 0.05f * camIntro,
            MathF.Sin(elev) * radius,
            MathF.Cos(elev) * radius);

        _camera.GlobalTransform = new Transform3D(
            Basis.LookingAt((camTarget - camPos).Normalized(), Vector3.Up),
            camPos);
        _skyDome.GlobalPosition = camPos;
        IntroRevealProgressChanged?.Invoke(camIntro);

        // 2) 中央折纸热气球：贴紧书页中央的立体折纸卡槽底座，绝不悬浮起飞！
        // 等书本放平过半（0.32s）后，热气球才如真实立体书机关般自底座向上展开挺立；选角与确认期间吊篮稳稳落座于书页纸槽内！
        var balloonU = Math.Clamp((introT - 0.32f) / 0.95f, 0f, 1f);
        var balloonFold = PapercraftBalloonKit.EaseOutBack(balloonU, 0.55f);
        var warmupFactor = _mounted
            ? 1f
            : _mounting
                ? PapercraftBalloonKit.SmootherStep(_mountProgress)
                : 0f;

        var bScaleY = Mathf.Lerp(0.02f, 1.0f, Math.Clamp(balloonFold, 0f, 1.05f));
        var bScaleXZ = Mathf.Lerp(0.74f, 1.0f, PapercraftBalloonKit.SmootherStep(balloonU));
        var swayAmp = Mathf.Lerp(0.008f, 0.016f, warmupFactor);

        _balloonAnchor.Visible = balloonU > 0.005f;
        _balloonAnchor.Position = new Vector3(0f, BalloonBaseY, BalloonCenterZ);
        _balloonAnchor.Scale = new Vector3(bScaleXZ, MathF.Max(0.01f, bScaleY), bScaleXZ);
        _balloonAnchor.Rotation = new Vector3(
            MathF.Sin(t * 1.15f) * swayAmp,
            MathF.Sin(t * 0.42f) * 0.045f + warmupFactor * 0.05f,
            MathF.Sin(t * 0.95f + 0.9f) * swayAmp);

        if (_burnerGlow != null)
        {
            var flicker = 0.88f + 0.12f * MathF.Sin(t * 11f);
            _burnerGlow.LightEnergy = warmupFactor * 1.25f * flicker;
        }

        if (_balloonPassenger != null && GodotObject.IsInstanceValid(_balloonPassenger))
        {
            _balloonPassenger.Rotation = new Vector3(
                0.04f + MathF.Sin(t * 2.0f) * 0.03f,
                MathF.Sin(t * 1.15f) * 0.24f,
                MathF.Sin(t * 1.7f) * 0.03f);
            _balloonPassenger.Scale = Vector3.One;
        }

        // 3) 11 枚 3D 折纸板角色立牌：底部折纸梯形脚与圆榫滑销严丝合缝插在书页凹槽轨道中滑动旋转（零魔法悬浮！）
        var count = _slots.Count;
        if (count == 0)
        {
            return;
        }

        var step = Mathf.Tau / count;
        var frontMostFocus = _selectedIndex;
        var hasConfirmDim = (_mounting || _mounted) && _confirmedIndex >= 0;

        for (var i = 0; i < count; i++)
        {
            var slot = _slots[i];

            if (slot.DetachedForBalloon)
            {
                UpdateDetachedCardFlight(slot);
                continue;
            }

            var isHovered = i == _hoveredIndex && !hasConfirmDim;
            var targetHover = isHovered ? 1f : 0f;
            slot.HoverBlend = dt > 0f
                ? Mathf.Lerp(slot.HoverBlend, targetHover, 1f - MathF.Exp(-14f * dt))
                : targetHover;

            var theta = i * step + _currentRingAngle;
            var sinT = MathF.Sin(theta);
            var cosT = MathF.Cos(theta);
            var frontness = (cosT + 1f) * 0.5f;

            var isFocused = i == frontMostFocus && !_dragging;

            // 严格沿书页雕刻的椭圆凹槽轨道滑动：底座贴合书页弧面 + 悬停时仅做轻微手指轻提（滑销仍稳在凹槽内）
            var x = sinT * RingRadiusX;
            var z = RingCenterZ + cosT * RingRadiusZ;
            var pageTrackY = PapercraftBalloonKit.EvaluateStudyBookSurfaceY(x) + 0.018f;
            var hoverTugY = slot.HoverBlend * 0.036f;
            var ringPos = new Vector3(x, pageTrackY + hoverTugY, z);

            var ringRotY = isFocused ? 0f : sinT * 0.42f * (0.42f + 0.58f * frontness);
            var ringRotX = isFocused ? -0.045f : -0.035f;
            var pageSlope = PapercraftBalloonKit.EvaluateStudyBookSlopeX(x);
            var ringRotZ = MathF.Atan(pageSlope) * MathF.Cos(ringRotY);
            var ringScale = Mathf.Lerp(0.76f, 0.92f, frontness)
                * (isFocused ? 1.06f : 1.0f)
                * (1f + slot.HoverBlend * 0.045f);

            // 真实立体书折页“翻身立起”：枢轴固定在凹槽轨道折痕上，从平贴书页（-88°）沿底边折痕干净翻折挺立！
            var standU = Math.Clamp((introT - slot.LaunchDelay) / 0.85f, 0f, 1f);
            if (standU < 1f)
            {
                var ease = PapercraftBalloonKit.EaseOutBack(standU, 0.48f);
                var smooth = PapercraftBalloonKit.SmootherStep(standU);
                var standRotX = Mathf.Lerp(-Mathf.Pi * 0.485f, ringRotX, Math.Clamp(ease, 0f, 1.04f));
                slot.Root.Position = new Vector3(x, pageTrackY, z);
                slot.Root.Rotation = new Vector3(standRotX, ringRotY, ringRotZ);
                slot.Root.Scale = Vector3.One * MathF.Max(0.01f, Mathf.Lerp(0.72f, ringScale, smooth));
                slot.Root.Visible = standU > 0.01f;
            }
            else
            {
                slot.Root.Visible = true;
                slot.Root.Position = ringPos;
                slot.Root.Rotation = new Vector3(ringRotX, ringRotY, ringRotZ);
                slot.Root.Scale = Vector3.One * ringScale;
            }

            var highlight = ((isFocused || isHovered) && !slot.Occupied && !hasConfirmDim) ? MathF.Max(isFocused ? 0.78f : 0f, slot.HoverBlend) : 0f;
            var depthDim = (1f - frontness) * 0.30f * (1f - slot.HoverBlend * 0.85f) + (hasConfirmDim ? 0.34f * warmupFactor : 0f);
            slot.FrontMaterial.SetShaderParameter("highlight", highlight);
            slot.FrontMaterial.SetShaderParameter("dim_amount", Math.Clamp(depthDim, 0f, 0.72f));
            slot.FrontMaterial.SetShaderParameter("alpha", hasConfirmDim ? Mathf.Lerp(1f, 0.65f, warmupFactor) : 1f);
        }
    }

    private void UpdateDetachedCardFlight(RingCardSlot slot)
    {
        if (_mounted)
        {
            slot.Root.Visible = false;
            return;
        }

        slot.Root.Visible = true;
        var u = PapercraftBalloonKit.SmootherStep(_mountProgress);
        var basketWorld = _balloonAnchor.Position + new Vector3(0f, _balloonMetrics.BasketRimY + 0.16f, 0f) * _balloonAnchor.Scale;
        var pos = slot.DetachStartPos.Lerp(basketWorld, u);
        pos.Y += MathF.Sin(_mountProgress * Mathf.Pi) * 0.72f;
        slot.Root.Position = pos;
        slot.Root.Rotation = new Vector3(
            Mathf.Lerp(slot.DetachStartRot.X, 0.15f, u),
            slot.DetachStartRot.Y + u * Mathf.Tau * 0.75f,
            Mathf.Lerp(slot.DetachStartRot.Z, 0f, u));
        slot.Root.Scale = slot.DetachStartScale.Lerp(Vector3.One * 0.12f, u);
        slot.FrontMaterial.SetShaderParameter("highlight", 1f);
        slot.FrontMaterial.SetShaderParameter("dim_amount", 0f);
        slot.FrontMaterial.SetShaderParameter("alpha", 1f - Math.Clamp((u - 0.72f) / 0.28f, 0f, 1f));
    }

    private void AttachPassengerPiece()
    {
        ClearPassenger();
        _balloonPassenger = PapercraftBalloonKit.MountCharacterInBalloon(_balloon, _balloonMetrics, _confirmedCharacterCode);
    }

    private void ClearPassenger()
    {
        if (_balloonPassenger != null && GodotObject.IsInstanceValid(_balloonPassenger))
        {
            _balloonPassenger.QueueFree();
        }

        _balloonPassenger = null;
    }

    private float AngleForIndex(int index)
    {
        if (_slots.Count == 0)
        {
            return 0f;
        }

        return -index * (Mathf.Tau / _slots.Count);
    }

    private int NearestIndexForAngle(float angle)
    {
        if (_slots.Count == 0)
        {
            return 0;
        }

        var step = Mathf.Tau / _slots.Count;
        var best = 0;
        var bestAbs = float.MaxValue;
        for (var i = 0; i < _slots.Count; i++)
        {
            var diff = MathF.Abs(ShortestAngleDelta(angle, -i * step));
            if (diff < bestAbs)
            {
                bestAbs = diff;
                best = i;
            }
        }

        return best;
    }

    private static float ShortestAngleDelta(float from, float to)
    {
        var diff = (to - from) % Mathf.Tau;
        if (diff > Mathf.Pi) diff -= Mathf.Tau;
        if (diff < -Mathf.Pi) diff += Mathf.Tau;
        return diff;
    }

    private int PickCardAtViewportPoint(Vector2 localPoint)
    {
        if (_slots.Count == 0 || Size.X <= 1f || Size.Y <= 1f)
        {
            return -1;
        }

        var vpSize = _viewport.Size;
        var vpPos = new Vector2(localPoint.X / Size.X * vpSize.X, localPoint.Y / Size.Y * vpSize.Y);
        var rayOrigin = _camera.ProjectRayOrigin(vpPos);
        var rayDir = _camera.ProjectRayNormal(vpPos);

        var bestIndex = -1;
        var bestDist = float.MaxValue;
        var halfW = CardWidth * 0.55f;
        var maxH = CardHeight * 1.05f;

        for (var i = 0; i < _slots.Count; i++)
        {
            var slot = _slots[i];
            if (!slot.Root.Visible || slot.DetachedForBalloon)
            {
                continue;
            }

            var inv = slot.Root.GlobalTransform.AffineInverse();
            var lo = inv * rayOrigin;
            var ld = (inv.Basis * rayDir).Normalized();
            if (MathF.Abs(ld.Z) < 1e-4f)
            {
                continue;
            }

            var tHit = -lo.Z / ld.Z;
            if (tHit <= 0f)
            {
                continue;
            }

            var hitLocal = lo + ld * tHit;
            if (MathF.Abs(hitLocal.X) <= halfW && hitLocal.Y >= -0.02f && hitLocal.Y <= maxH)
            {
                var worldHit = slot.Root.GlobalTransform * hitLocal;
                var camDist = rayOrigin.DistanceTo(worldHit);
                if (camDist < bestDist)
                {
                    bestDist = camDist;
                    bestIndex = i;
                }
            }
        }

        return bestIndex;
    }
}
