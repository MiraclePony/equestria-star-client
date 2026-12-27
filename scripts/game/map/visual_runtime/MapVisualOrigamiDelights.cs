using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace EquestriaStar.Game.Map.VisualRuntime;

public sealed record MapVisualDelightsSnapshot(
    int TrainCount,
    int BalloonTargets,
    int SailboatCount,
    int BirdCount,
    int CrystalHeartCount,
    int AmbientEmitterCount,
    int CloudCount,
    int ButterflyCount,
    int WaveCrestCount,
    int ActiveBounces,
    int ActiveParticles,
    int ActivePopups,
    int TotalInteractions,
    Vector3 FirstTrainPosition,
    Vector3 FirstSailboatPosition,
    Vector3 FirstBirdPosition,
    Vector3 FirstButterflyPosition,
    Vector3 FirstCloudPosition);

/// <summary>
/// 阳光折纸立体书全图动态与互动彩蛋运行层（纯运行时，不污染静态 PCK 契约，对局移动选格时自动让路）：
///   【持续环境动态】
///     1. 双环线“友谊快车”折纸小火车（进站自动减速鸣笛吐蒸汽 + 平时稳定吐纸云）
///     2. 水晶帝国 / 水晶城堡 悬浮自转「水晶爱心」与魔法微尘
///     3. 天空拍翅盘旋的 2 群折纸飞鸟/飞马剪影（6 只）
///     4. 海面随波巡航的 3 艘折纸小帆船
///     5. 地标专属呼吸烟囱与风车（方糖屋烘焙烟、天气工厂彩虹云、火山烟圈、暮光/韵律之树星尘、旋转风车/庆典星环）
///   【空闲态点击互动彩蛋】
///     1. 地标建筑 Q 弹回弹 + 连击庆祝（2~3 连点触发超级庆祝喷泉）+ 专属 3D 弹跳道具（纸杯蛋糕/红苹果/3D 彩虹拱/旋转金币/魔法星环/熔岩球/车站蒸汽）
///     2. 点击小火车：波浪接力跳（车头→车厢1→车厢2）+ 加速冲刺 + 连点解锁彩虹蒸汽尾迹
///     3. 点击折纸帆船：压浪跳跃 + 水花 + 六角水波涟漪 + 鼓帆加速
///     4. 点击天空折纸飞鸟：360° 空中翻滚 + 彩虹星光尾迹 + 加速盘旋
///     5. 点击空中漂浮热气球：轻盈上浮摇晃 + 金色折纸星星喷泉
///     6. 点击空白蓝海面：双圈扩散折纸六角水波涟漪 + 蹦跳水珠；点击外围绿草地：冒出一朵几秒后优雅合拢的立体书小折纸花！
/// </summary>
public sealed class MapVisualOrigamiDelights
{
    private sealed class TrainRouteData
    {
        public string[] Stations { get; set; } = [];
        public float[][] Points { get; set; } = [];
    }

    private sealed class OrigamiTrain
    {
        public required Node3D Root;
        public required Node3D Locomotive;
        public required Node3D ChimneyTip;
        public Node3D? CaboosePennant;
        public required List<Node3D> Carriages;
        public required float[] CarriageOffsets;
        public required Vector3[] Points;
        public required float[] CumLengths;
        public required float TotalLength;
        public required List<Vector3> StationAnchors;
        public float Distance;
        public float BaseSpeed;
        public float CurrentSpeedMul = 1.0f;
        public float BoostTimer;
        public float RainbowSteamTimer;
        public float HopTimer;
        public float PuffCooldown;
        public float StationWhistleCooldown;
        public int ClickCombo;
        public float ComboResetTimer;
        public Vector3 WorldPosition;
    }

    private sealed class OrigamiSailboat
    {
        public required Node3D Root;
        public Node3D? Pennant;
        public Vector3 Center;
        public float RadiusX;
        public float RadiusZ;
        public float Angle;
        public float BaseAngularSpeed;
        public float Phase;
        public float BoostTimer;
        public float HopTimer;
        public float WakeCooldown;
        public Vector3 WorldPosition;
    }

    private sealed class OrigamiCloud
    {
        public required Node3D Root;
        public Vector3 Origin;
        public float DriftSpan;
        public float DriftSpeed;
        public float Phase;
        public float BobAmp;
        public float BounceTimer;
        public Vector3 WorldPosition;
    }

    private sealed class OrigamiButterfly
    {
        public required Node3D Root;
        public required Node3D LeftWing;
        public required Node3D RightWing;
        public Vector3 Anchor;
        public float RadiusX;
        public float RadiusZ;
        public float Altitude;
        public float Speed;
        public float Phase;
        public float FlapSpeed;
        public float FlutterBoostTimer;
        public Vector3 WorldPosition;
    }

    private sealed class CoastalWaveCrest
    {
        public required Node3D Node;
        public Vector3 BasePos;
        public Vector3 TravelDir;
        public float TravelSpan;
        public float Speed;
        public float Phase;
    }

    private sealed class OrigamiBird
    {
        public required Node3D Root;
        public required Node3D LeftWing;
        public required Node3D RightWing;
        public Vector3 OrbitCenter;
        public float OrbitRadiusX;
        public float OrbitRadiusZ;
        public float Altitude;
        public float Angle;
        public float BaseAngularSpeed;
        public float FlapPhase;
        public float RollTimer;
        public float BoostTimer;
        public float TrailCooldown;
        public Vector3 WorldPosition;
    }

    private sealed class FloatingCrystalHeart
    {
        public required Node3D Node;
        public required string CellCode;
        public Vector3 RestPos;
        public float Phase;
        public float SpinBoostTimer;
        public float SparkleCooldown;
    }

    private sealed class SpinningOrnament
    {
        public required Node3D Node;
        public Vector3 Axis;
        public float Speed;
    }

    private sealed class AmbientEmitter
    {
        public required Vector3 WorldPos;
        public required AmbientKind Kind;
        public float Cooldown;
        public float Interval;
    }

    private enum AmbientKind
    {
        BakerySmoke,
        WeatherCloud,
        VolcanoSmoke,
        MagicMote
    }

    private sealed class BounceState
    {
        public required Node3D Target;
        public required Transform3D Rest;
        public float Elapsed;
        public float Duration;
        public float Strength;
        public bool IsBalloon;
    }

    private sealed class OrigamiParticle
    {
        public required MeshInstance3D Node;
        public Vector3 Velocity;
        public Vector3 Spin;
        public float Gravity;
        public float Drag;
        public float Age;
        public float Life;
        public float StartScale;
        public float EndScale;
        public bool BounceFloor;
        public float FloorY;
    }

    private sealed class PopupToy
    {
        public required Node3D Node;
        public required PopupKind Kind;
        public Vector3 Origin;
        public float Age;
        public float Life;
        public float MaxScale;
        public float SpinSpeed;
        public float RiseHeight;
    }

    private enum PopupKind
    {
        FloatingProp,
        ExpandingRing,
        RainbowArch,
        WaterRipple,
        MeadowFlower
    }

    private enum BurstTheme
    {
        Confetti,
        CrystalMagic,
        RainbowCloud,
        VolcanoSmoke,
        StationSteam,
        NatureLeaves,
        BalloonStars,
        WaterSplash,
        GoldCoins
    }

    private readonly List<OrigamiTrain> _trains = [];
    private readonly List<Node3D> _balloons = [];
    private readonly List<OrigamiSailboat> _sailboats = [];
    private readonly List<OrigamiBird> _birds = [];
    private readonly List<OrigamiCloud> _clouds = [];
    private readonly List<OrigamiButterfly> _butterflies = [];
    private readonly List<CoastalWaveCrest> _waveCrests = [];
    private readonly List<FloatingCrystalHeart> _crystalHearts = [];
    private readonly List<SpinningOrnament> _ornaments = [];
    private readonly List<AmbientEmitter> _emitters = [];
    private readonly Dictionary<ulong, BounceState> _bounces = new();
    private readonly List<OrigamiParticle> _particles = [];
    private readonly List<PopupToy> _popups = [];
    private readonly Dictionary<string, (int Count, float Timer)> _cellCombos = new(StringComparer.Ordinal);
    private readonly Dictionary<string, StandardMaterial3D> _materials = new(StringComparer.Ordinal);
    private readonly RandomNumberGenerator _rng = new();

    private Node3D? _mapRoot;
    private Node3D? _effectsRoot;
    private float _cellRadius = 0.55f;
    private float _seaY = -0.52f;
    private float _meadowY = -0.135f;
    private float _shoreZ;
    private Aabb _boardBounds;
    private double _clock;
    private int _totalInteractions;
    private Mesh? _diamondMesh;
    private Mesh? _cloudMesh;
    private Mesh? _starMesh;
    private Mesh? _coinMesh;

    public bool Enabled { get; set; } = true;

    public void Attach(Node3D mapRoot)
    {
        Detach();
        _mapRoot = mapRoot;
        _clock = 0.0;
        _rng.Seed = 20261227UL;

        var metadata = mapRoot.GetNodeOrNull("BakeMetadata");
        if (metadata?.HasMeta("cell_diameter") == true)
            _cellRadius = Math.Max(0.25f, metadata.GetMeta("cell_diameter").AsSingle() * 0.5f);

        _meadowY = -_cellRadius * 0.245f;
        var sea = mapRoot.GetNodeOrNull<Node3D>("World/ContinentalScenery/Sea");
        _seaY = sea != null ? sea.GlobalPosition.Y : -_cellRadius * 0.90f;

        ComputeBoardBounds(mapRoot);

        _effectsRoot = new Node3D { Name = "RuntimeOrigamiDelights" };
        mapRoot.AddChild(_effectsRoot);

        BuildSharedParticleMeshes();
        CollectBalloons(mapRoot);
        SpawnTrainsFromBakedRoutes(mapRoot);
        SpawnCrystalHeartsAndOrnaments(mapRoot);
        SpawnAmbientLandmarkEmitters(mapRoot);
        SpawnOrigamiSailboats();
        SpawnOrigamiBirds(mapRoot);
        SpawnDriftingOrigamiClouds(mapRoot);
        SpawnOrigamiButterflies(mapRoot);
        SpawnCoastalWaveCrests();
    }

    public void Detach()
    {
        foreach (var b in _bounces.Values)
        {
            if (GodotObject.IsInstanceValid(b.Target))
                b.Target.Transform = b.Rest;
        }
        _bounces.Clear();
        _trains.Clear();
        _balloons.Clear();
        _sailboats.Clear();
        _birds.Clear();
        _clouds.Clear();
        _butterflies.Clear();
        _waveCrests.Clear();
        _crystalHearts.Clear();
        _ornaments.Clear();
        _emitters.Clear();
        _particles.Clear();
        _popups.Clear();
        _cellCombos.Clear();
        _materials.Clear();
        if (GodotObject.IsInstanceValid(_effectsRoot))
        {
            _effectsRoot!.GetParent()?.RemoveChild(_effectsRoot);
            _effectsRoot.QueueFree();
        }
        _effectsRoot = null;
        _mapRoot = null;
        _totalInteractions = 0;
        _clock = 0.0;
    }

    public MapVisualDelightsSnapshot Snapshot()
    {
        var firstTrain = _trains.Count > 0 ? _trains[0].WorldPosition : Vector3.Zero;
        var firstBoat = _sailboats.Count > 0 ? _sailboats[0].WorldPosition : Vector3.Zero;
        var firstBird = _birds.Count > 0 ? _birds[0].WorldPosition : Vector3.Zero;
        var firstButterfly = _butterflies.Count > 0 ? _butterflies[0].WorldPosition : Vector3.Zero;
        var firstCloud = _clouds.Count > 0 ? _clouds[0].WorldPosition : Vector3.Zero;
        return new(
            _trains.Count,
            _balloons.Count,
            _sailboats.Count,
            _birds.Count,
            _crystalHearts.Count,
            _emitters.Count,
            _clouds.Count,
            _butterflies.Count,
            _waveCrests.Count,
            _bounces.Count,
            _particles.Count,
            _popups.Count,
            _totalInteractions,
            firstTrain,
            firstBoat,
            firstBird,
            firstButterfly,
            firstCloud);
    }

    public void Advance(double delta)
    {
        if (!Enabled || !GodotObject.IsInstanceValid(_effectsRoot)) return;
        var dt = (float)Math.Clamp(delta, 0.0, 0.1);
        if (dt <= 0f) return;
        _clock += dt;

        AdvanceCombos(dt);
        AdvanceTrains(dt);
        AdvanceCrystalHeartsAndOrnaments(dt);
        AdvanceAmbientEmitters(dt);
        AdvanceSailboats(dt);
        AdvanceBirds(dt);
        AdvanceClouds(dt);
        AdvanceButterflies(dt);
        AdvanceCoastalWaveCrests(dt);
        AdvanceBounces(dt);
        AdvancePopups(dt);
        AdvanceParticles(dt);
    }

    /// <summary>
    /// 空闲态射线检测：依次检测 折纸小火车 → 漂浮热气球 → 空中折纸飞鸟 → 海面折纸帆船 →
    /// 若允许空白地表彩蛋，则在蓝海面荡起折纸六角水波涟漪、在外围绿草地绽放立体书小花！
    /// </summary>
    public bool TryInteractWorldRay(Vector3 rayOrigin, Vector3 rayDir, bool allowAmbientSurface = false)
    {
        if (!Enabled || !GodotObject.IsInstanceValid(_effectsRoot)) return false;
        var dir = rayDir.Normalized();

        // 1. Origami Trains (highest priority!)
        OrigamiTrain? hitTrain = null;
        var bestT = float.MaxValue;
        var trainHitRadius = _cellRadius * 0.36f;
        foreach (var train in _trains)
        {
            var center = train.WorldPosition + Vector3.Up * (_cellRadius * 0.14f);
            if (RayHitsSphere(rayOrigin, dir, center, trainHitRadius, out var t) && t < bestT)
            {
                bestT = t;
                hitTrain = train;
            }
            foreach (var car in train.Carriages)
            {
                if (!GodotObject.IsInstanceValid(car)) continue;
                var cc = car.GlobalPosition + Vector3.Up * (_cellRadius * 0.12f);
                if (RayHitsSphere(rayOrigin, dir, cc, trainHitRadius * 0.85f, out var tc) && tc < bestT)
                {
                    bestT = tc;
                    hitTrain = train;
                }
            }
        }
        if (hitTrain != null)
        {
            TriggerTrainWhistleBoost(hitTrain);
            return true;
        }

        // 2. Floating Origami Hot-Air Balloons
        Node3D? hitBalloon = null;
        bestT = float.MaxValue;
        var balloonHitRadius = _cellRadius * 0.90f;
        foreach (var balloon in _balloons)
        {
            if (!GodotObject.IsInstanceValid(balloon)) continue;
            var center = balloon.GlobalPosition + Vector3.Up * (_cellRadius * 0.35f);
            if (RayHitsSphere(rayOrigin, dir, center, balloonHitRadius, out var t) && t < bestT)
            {
                bestT = t;
                hitBalloon = balloon;
            }
        }
        if (hitBalloon != null)
        {
            TriggerBalloonDelight(hitBalloon);
            return true;
        }

        // 3. Soaring Origami Paper Birds
        OrigamiBird? hitBird = null;
        bestT = float.MaxValue;
        var birdHitRadius = _cellRadius * 0.52f;
        foreach (var bird in _birds)
        {
            if (RayHitsSphere(rayOrigin, dir, bird.WorldPosition, birdHitRadius, out var t) && t < bestT)
            {
                bestT = t;
                hitBird = bird;
            }
        }
        if (hitBird != null)
        {
            TriggerBirdBarrelRoll(hitBird);
            return true;
        }

        // 4. Cruising Origami Paper Sailboats
        OrigamiSailboat? hitBoat = null;
        bestT = float.MaxValue;
        var boatHitRadius = _cellRadius * 0.62f;
        foreach (var boat in _sailboats)
        {
            var center = boat.WorldPosition + Vector3.Up * (_cellRadius * 0.22f);
            if (RayHitsSphere(rayOrigin, dir, center, boatHitRadius, out var t) && t < bestT)
            {
                bestT = t;
                hitBoat = boat;
            }
        }
        if (hitBoat != null)
        {
            TriggerSailboatSplashBoost(hitBoat);
            return true;
        }

        // 4b. Drifting Origami Sky Clouds (click for rainbow sunshower!)
        OrigamiCloud? hitCloud = null;
        bestT = float.MaxValue;
        var cloudHitRadius = _cellRadius * 0.82f;
        foreach (var cloud in _clouds)
        {
            if (RayHitsSphere(rayOrigin, dir, cloud.WorldPosition, cloudHitRadius, out var t) && t < bestT)
            {
                bestT = t;
                hitCloud = cloud;
            }
        }
        if (hitCloud != null)
        {
            TriggerCloudSunshower(hitCloud);
            return true;
        }

        // 4c. Fluttering Origami Butterflies (click for playful sparkle spiral!)
        OrigamiButterfly? hitButterfly = null;
        bestT = float.MaxValue;
        var bfHitRadius = _cellRadius * 0.42f;
        foreach (var bf in _butterflies)
        {
            if (RayHitsSphere(rayOrigin, dir, bf.WorldPosition, bfHitRadius, out var t) && t < bestT)
            {
                bestT = t;
                hitButterfly = bf;
            }
        }
        if (hitButterfly != null)
        {
            TriggerButterflySparkle(hitButterfly);
            return true;
        }

        // 5. Open Sea Water Ripples / Outer Meadow Pop-Up Origami Daisy!
        if (allowAmbientSurface && dir.Y < -0.05f)
        {
            // Check Northern Meadow Shelf first (above sea level)
            var tMeadow = (_meadowY - rayOrigin.Y) / dir.Y;
            if (tMeadow > 0f && tMeadow < 120f)
            {
                var mp = rayOrigin + dir * tMeadow;
                var inMeadowZone = mp.Z < _shoreZ - _cellRadius * 0.4f
                    && mp.X > _boardBounds.Position.X - _cellRadius * 12f
                    && mp.X < _boardBounds.End.X + _cellRadius * 12f
                    && mp.Z > _boardBounds.Position.Z - _cellRadius * 9f;
                if (inMeadowZone)
                {
                    TriggerMeadowFlowerPop(new Vector3(mp.X, _meadowY, mp.Z));
                    return true;
                }
            }

            // Otherwise check Open Paper Sea!
            var tSea = (_seaY - rayOrigin.Y) / dir.Y;
            if (tSea > 0f && tSea < 140f)
            {
                var sp = rayOrigin + dir * tSea;
                if (sp.X > _boardBounds.Position.X - _cellRadius * 15f
                    && sp.X < _boardBounds.End.X + _cellRadius * 15f
                    && sp.Z > _shoreZ - _cellRadius * 1.0f
                    && sp.Z < _boardBounds.End.Z + _cellRadius * 10f)
                {
                    TriggerSeaWaterRipple(new Vector3(sp.X, _seaY + _cellRadius * 0.02f, sp.Z));
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>空闲态点击棋盘格子触发折纸地标 Q 弹回弹 + 连击升级 + 专属 3D 立体书弹跳道具！</summary>
    public bool TriggerCellEasterEgg(string cellCode, string cellName, IReadOnlyList<string>? tags)
    {
        if (!Enabled || !GodotObject.IsInstanceValid(_mapRoot) || !GodotObject.IsInstanceValid(_effectsRoot))
            return false;

        var cellNode = _mapRoot!.GetNodeOrNull<Node3D>($"BoardVisual/CellVisuals/{cellCode}");
        if (cellNode == null) return false;

        // Track rapid-click combo (within 2.8s -> bigger bounce + extra celebration fountain!)
        var combo = 1;
        if (_cellCombos.TryGetValue(cellCode, out var prev))
            combo = Math.Min(4, prev.Count + 1);
        _cellCombos[cellCode] = (combo, 2.8f);

        var customRoot = cellNode.GetNodeOrNull<Node3D>("Visual/CustomVisualRoot");
        var isLandmark = customRoot != null && customRoot.GetChildCount() > 0;
        var bounceTarget = isLandmark ? customRoot! : cellNode.GetNodeOrNull<Node3D>("Visual") ?? cellNode;

        var comboMul = 1.0f + (combo - 1) * 0.22f;
        StartBounce(bounceTarget, duration: isLandmark ? 0.48f : 0.34f, strength: (isLandmark ? 1.0f : 0.55f) * comboMul, isBalloon: false);

        var theme = ResolveTheme(cellCode, cellName, tags);
        var burstOrigin = cellNode.GlobalPosition + Vector3.Up * (_cellRadius * (isLandmark ? 0.44f : 0.16f));
        var count = (isLandmark ? 12 : 7) + (combo >= 2 ? 7 : 0);
        SpawnThemedBurst(burstOrigin, theme, count);

        // Spawn Landmark-Specific 3D Pop-Up Toy Prop!
        SpawnLandmarkSignatureToy(cellCode, cellName, cellNode.GlobalPosition, tags, combo);

        // If Crystal Empire / Crystal Castle clicked, super-spin its floating Crystal Heart too!
        foreach (var heart in _crystalHearts)
        {
            if (heart.CellCode == cellCode) heart.SpinBoostTimer = 2.4f;
        }

        // If a Station is clicked, give any nearby train a cheerful whistle puff!
        if (tags != null && tags.Any(t => string.Equals(t, "STATION", StringComparison.OrdinalIgnoreCase)))
        {
            foreach (var train in _trains)
            {
                if (train.WorldPosition.DistanceTo(cellNode.GlobalPosition) < _cellRadius * 4.5f)
                {
                    train.HopTimer = 0.42f;
                    if (GodotObject.IsInstanceValid(train.ChimneyTip))
                        SpawnSingleSteamPuff(train.ChimneyTip.GlobalPosition, big: true, rainbow: false);
                }
            }
        }

        _totalInteractions++;
        return true;
    }

    public void TriggerTrainWhistleForTesting(int trainIndex = 0)
    {
        if (trainIndex >= 0 && trainIndex < _trains.Count)
            TriggerTrainWhistleBoost(_trains[trainIndex]);
    }

    public void TriggerSailboatForTesting(int idx = 0)
    {
        if (idx >= 0 && idx < _sailboats.Count)
            TriggerSailboatSplashBoost(_sailboats[idx]);
    }

    public void TriggerBirdForTesting(int idx = 0)
    {
        if (idx >= 0 && idx < _birds.Count)
            TriggerBirdBarrelRoll(_birds[idx]);
    }

    public void TriggerSeaRippleForTesting()
    {
        var p = new Vector3(_boardBounds.Position.X - _cellRadius * 2.5f, _seaY + _cellRadius * 0.02f, _boardBounds.End.Z + _cellRadius * 1.5f);
        TriggerSeaWaterRipple(p);
    }

    public void TriggerMeadowFlowerForTesting()
    {
        var p = new Vector3(_boardBounds.GetCenter().X, _meadowY, _shoreZ - _cellRadius * 2.2f);
        TriggerMeadowFlowerPop(p);
    }

    public void TriggerCloudSunshowerForTesting(int idx = 0)
    {
        if (idx >= 0 && idx < _clouds.Count)
            TriggerCloudSunshower(_clouds[idx]);
    }

    public void TriggerButterflySparkleForTesting(int idx = 0)
    {
        if (idx >= 0 && idx < _butterflies.Count)
            TriggerButterflySparkle(_butterflies[idx]);
    }

    private void TriggerCloudSunshower(OrigamiCloud cloud)
    {
        cloud.BounceTimer = 0.72f;
        SpawnThemedBurst(cloud.WorldPosition + Vector3.Down * (_cellRadius * 0.12f), BurstTheme.RainbowCloud, 14);
        SpawnThemedBurst(cloud.WorldPosition + Vector3.Down * (_cellRadius * 0.16f), BurstTheme.WaterSplash, 8);
        _totalInteractions++;
    }

    private void TriggerButterflySparkle(OrigamiButterfly bf)
    {
        bf.FlutterBoostTimer = 2.0f;
        SpawnThemedBurst(bf.WorldPosition, BurstTheme.BalloonStars, 10);
        _totalInteractions++;
    }

    private void TriggerTrainWhistleBoost(OrigamiTrain train)
    {
        train.ClickCombo = train.ComboResetTimer > 0f ? Math.Min(3, train.ClickCombo + 1) : 1;
        train.ComboResetTimer = 3.2f;
        train.BoostTimer = 2.6f;
        train.HopTimer = 0.78f; // staggered wave-relay hop across loco -> tender -> coach 1 -> coach 2!
        if (train.ClickCombo >= 2)
            train.RainbowSteamTimer = 3.0f;

        var origin = GodotObject.IsInstanceValid(train.ChimneyTip)
            ? train.ChimneyTip.GlobalPosition
            : train.WorldPosition + Vector3.Up * (_cellRadius * 0.28f);
        SpawnThemedBurst(origin, train.RainbowSteamTimer > 0f ? BurstTheme.RainbowCloud : BurstTheme.StationSteam, 12);
        _totalInteractions++;
    }

    private void TriggerBalloonDelight(Node3D balloon)
    {
        StartBounce(balloon, duration: 0.68f, strength: 1.2f, isBalloon: true);
        var origin = balloon.GlobalPosition + Vector3.Up * (_cellRadius * 0.30f);
        SpawnThemedBurst(origin, BurstTheme.BalloonStars, 16);
        SpawnExpandingRing(origin, "f6d458", _cellRadius * 0.75f, 0.72f);
        _totalInteractions++;
    }

    private void TriggerSailboatSplashBoost(OrigamiSailboat boat)
    {
        boat.BoostTimer = 2.6f;
        boat.HopTimer = 0.48f;
        var origin = boat.WorldPosition + Vector3.Up * (_cellRadius * 0.05f);
        SpawnThemedBurst(origin, BurstTheme.WaterSplash, 10);
        SpawnWaterRipple(new Vector3(origin.X, _seaY + _cellRadius * 0.02f, origin.Z), 0.95f, _cellRadius * 0.95f);
        _totalInteractions++;
    }

    private void TriggerBirdBarrelRoll(OrigamiBird bird)
    {
        bird.RollTimer = 0.65f;
        bird.BoostTimer = 2.4f;
        SpawnThemedBurst(bird.WorldPosition, BurstTheme.RainbowCloud, 9);
        _totalInteractions++;
    }

    private void TriggerSeaWaterRipple(Vector3 worldPos)
    {
        SpawnWaterRipple(worldPos, 1.05f, _cellRadius * 1.15f);
        SpawnWaterRipple(worldPos + Vector3.Up * 0.004f, 0.72f, _cellRadius * 0.72f);
        SpawnThemedBurst(worldPos + Vector3.Up * (_cellRadius * 0.06f), BurstTheme.WaterSplash, 7);
        _totalInteractions++;
    }

    private void TriggerMeadowFlowerPop(Vector3 worldPos)
    {
        SpawnPopUpMeadowDaisy(worldPos);
        SpawnThemedBurst(worldPos + Vector3.Up * (_cellRadius * 0.12f), BurstTheme.NatureLeaves, 6);
        _totalInteractions++;
    }

    // ─────────────────────────── 1. SIGNATURE 3D POP-UP LANDMARK TOYS ───────────────────────────

    private void SpawnLandmarkSignatureToy(string code, string name, Vector3 cellPos, IReadOnlyList<string>? tags, int combo)
    {
        var r = _cellRadius;
        var n = name ?? "";

        // Sweet Apple Acres -> 3 bouncy origami red apples tumbling out!
        if (code == "A4" || n.Contains("苹果"))
        {
            for (var i = 0; i < 3 + (combo >= 2 ? 2 : 0); i++)
            {
                var apple = new MeshInstance3D
                {
                    Mesh = new SphereMesh { Radius = r * 0.075f, Height = r * 0.14f, RadialSegments = 6, Rings = 4 },
                    MaterialOverride = PaperMat(i % 2 == 0 ? "df4e48" : "e86652"),
                    Position = _effectsRoot!.ToLocal(cellPos + Vector3.Up * (r * 0.45f))
                };
                _effectsRoot.AddChild(apple);
                var ang = i * Mathf.Tau / 3f + _rng.RandfRange(-0.3f, 0.3f);
                _particles.Add(new OrigamiParticle
                {
                    Node = apple,
                    Velocity = new Vector3(Mathf.Cos(ang) * r * 0.65f, r * _rng.RandfRange(1.1f, 1.55f), Mathf.Sin(ang) * r * 0.65f),
                    Spin = new Vector3(_rng.RandfRange(-5f, 5f), _rng.RandfRange(-5f, 5f), _rng.RandfRange(-5f, 5f)),
                    Gravity = -3.2f * r,
                    Drag = 0.25f,
                    Life = 1.45f,
                    StartScale = 1.0f,
                    EndScale = 1.0f,
                    BounceFloor = true,
                    FloorY = cellPos.Y + r * 0.08f
                });
            }
            return;
        }

        // Sugar Cube Corner / School / Fashion Shop -> Spinning Origami Cupcake!
        if (code is "A13" or "A6" or "A16" || n.Contains("方糖") || n.Contains("时装"))
        {
            var cup = new Node3D { Position = _effectsRoot!.ToLocal(cellPos + Vector3.Up * (r * 0.55f)) };
            var baseCyl = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = r * 0.10f, BottomRadius = r * 0.072f, Height = r * 0.10f, RadialSegments = 7 },
                MaterialOverride = PaperMat("e6b25c")
            };
            var frost = new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = r * 0.105f, Height = r * 0.12f, RadialSegments = 7, Rings = 4 },
                MaterialOverride = PaperMat("f6a4c2"),
                Position = new Vector3(0, r * 0.065f, 0)
            };
            var cherry = new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = r * 0.032f, Height = r * 0.064f, RadialSegments = 6, Rings = 3 },
                MaterialOverride = PaperMat("df4852"),
                Position = new Vector3(0, r * 0.13f, 0)
            };
            cup.AddChild(baseCyl);
            cup.AddChild(frost);
            cup.AddChild(cherry);
            _effectsRoot.AddChild(cup);
            _popups.Add(new PopupToy
            {
                Node = cup,
                Kind = PopupKind.FloatingProp,
                Origin = cup.Position,
                Life = 1.35f,
                MaxScale = 1.05f + (combo - 1) * 0.15f,
                SpinSpeed = 4.2f,
                RiseHeight = r * 0.65f
            });
            return;
        }

        // Weather Factory / Cloudsdale / Rainbow Falls / Rainbow Dash House -> Blooming 3D Origami Rainbow Arch!
        if (code is "L7" or "L8" or "K9" or "K8" or "A7" || n.Contains("天气") || n.Contains("云中") || n.Contains("彩虹"))
        {
            SpawnRainbowArch(cellPos + Vector3.Up * (r * 0.35f), 1.45f);
            return;
        }

        // Markets / Las Pegasus / Grand Hotel / Commercial Street / Manehattan -> Fountain of Spinning Gold Coins!
        if (code is "A9" or "E2" or "L2" or "F9" or "E7" or "A10" || n.Contains("集市") || n.Contains("高档") || n.Contains("维加斯") || n.Contains("商业"))
        {
            var coinCount = 5 + (combo >= 2 ? 4 : 0);
            for (var i = 0; i < coinCount; i++)
            {
                var coin = new MeshInstance3D
                {
                    Mesh = _coinMesh,
                    MaterialOverride = PaperMat(i % 3 == 0 ? "fae070" : "ebb83e"),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    Position = _effectsRoot!.ToLocal(cellPos + Vector3.Up * (r * 0.42f))
                };
                _effectsRoot.AddChild(coin);
                var ang = i * Mathf.Tau / coinCount + _rng.RandfRange(-0.2f, 0.2f);
                _particles.Add(new OrigamiParticle
                {
                    Node = coin,
                    Velocity = new Vector3(Mathf.Cos(ang) * r * 0.55f, r * _rng.RandfRange(1.3f, 1.85f), Mathf.Sin(ang) * r * 0.55f),
                    Spin = new Vector3(0f, 11f, 3.5f),
                    Gravity = -2.8f * r,
                    Drag = 0.2f,
                    Life = 1.15f,
                    StartScale = r * 0.085f,
                    EndScale = r * 0.085f
                });
            }
            return;
        }

        // Crystal / Royal / Magic Landmarks -> Rising Rotating Star Magic Ring!
        if (code is "C10" or "C5" or "C9" or "A2" or "B22" or "F5" or "F3" || n.Contains("水晶") || n.Contains("暮光") || n.Contains("韵律") || n.Contains("皇城") || n.Contains("宴会"))
        {
            var ringHex = n.Contains("水晶") ? "8adcf8" : "f6d660";
            SpawnExpandingRing(cellPos + Vector3.Up * (r * 0.42f), ringHex, r * (0.85f + combo * 0.12f), 0.95f);
            if (combo >= 2)
                SpawnExpandingRing(cellPos + Vector3.Up * (r * 0.62f), "f4a6cc", r * 0.65f, 0.85f);
            return;
        }

        // Volcano / Dragon Lands / Tartarus -> Expanding Smoke Ring + Lava Orbs!
        if (code is "H6" or "G1" or "D6" || n.Contains("巨龙") || n.Contains("地狱"))
        {
            SpawnExpandingRing(cellPos + Vector3.Up * (r * 0.55f), "867c84", r * 0.72f, 1.05f);
            return;
        }

        // Combo 2+ on ANY cell gives a cheerful golden star ring!
        if (combo >= 2)
            SpawnExpandingRing(cellPos + Vector3.Up * (r * 0.28f), "f6d660", r * 0.65f, 0.75f);
    }

    private void SpawnRainbowArch(Vector3 worldPos, float life)
    {
        if (!GodotObject.IsInstanceValid(_effectsRoot)) return;
        var arch = new Node3D { Position = _effectsRoot!.ToLocal(worldPos) };
        var r = _cellRadius;
        var colors = new[] { "ee6c6c", "f4a454", "f6de62", "72cf84", "6ec0ee", "b288ee" };
        const int segs = 9;
        for (var band = 0; band < colors.Length; band++)
        {
            var mat = PaperMat(colors[band]);
            var rad = r * (0.48f - band * 0.036f);
            for (var s = 0; s < segs; s++)
            {
                var a0 = Mathf.Pi * s / segs;
                var a1 = Mathf.Pi * (s + 1) / segs;
                var am = (a0 + a1) * 0.5f;
                var p = new Vector3(Mathf.Cos(am) * rad, Mathf.Sin(am) * rad, 0f);
                var segLen = rad * (a1 - a0) * 1.12f;
                arch.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(segLen, r * 0.034f, r * 0.042f) },
                    MaterialOverride = mat,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    Position = p,
                    Rotation = new Vector3(0f, 0f, am - Mathf.Pi * 0.5f)
                });
            }
        }
        arch.RotationDegrees = new Vector3(0f, _rng.RandfRange(-25f, 25f), 0f);
        _effectsRoot.AddChild(arch);
        _popups.Add(new PopupToy
        {
            Node = arch,
            Kind = PopupKind.RainbowArch,
            Origin = arch.Position,
            Life = life,
            MaxScale = 1.0f,
            SpinSpeed = 0.55f,
            RiseHeight = r * 0.16f
        });
    }

    private void SpawnExpandingRing(Vector3 worldPos, string hex, float maxRadius, float life)
    {
        if (!GodotObject.IsInstanceValid(_effectsRoot)) return;
        var ring = new Node3D { Position = _effectsRoot!.ToLocal(worldPos) };
        var mat = PaperMat(hex);
        const int sides = 8;
        for (var i = 0; i < sides; i++)
        {
            var a = i * Mathf.Tau / sides;
            ring.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.44f, 0.055f, 0.065f) },
                MaterialOverride = mat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = new Vector3(Mathf.Cos(a) * 0.52f, 0f, Mathf.Sin(a) * 0.52f),
                Rotation = new Vector3(0f, -a + Mathf.Pi * 0.5f, 0f)
            });
        }
        _effectsRoot.AddChild(ring);
        _popups.Add(new PopupToy
        {
            Node = ring,
            Kind = PopupKind.ExpandingRing,
            Origin = ring.Position,
            Life = life,
            MaxScale = maxRadius,
            SpinSpeed = 2.8f,
            RiseHeight = _cellRadius * 0.45f
        });
    }

    private void SpawnWaterRipple(Vector3 worldPos, float life, float maxRadius)
    {
        if (!GodotObject.IsInstanceValid(_effectsRoot)) return;
        var ripple = new Node3D { Position = _effectsRoot!.ToLocal(worldPos) };
        var mat = PaperMat("eaf8fc");
        const int sides = 6; // Hexagonal origami water ripple!
        for (var i = 0; i < sides; i++)
        {
            var a = i * Mathf.Tau / sides;
            ripple.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.56f, 0.025f, 0.055f) },
                MaterialOverride = mat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = new Vector3(Mathf.Cos(a) * 0.50f, 0f, Mathf.Sin(a) * 0.50f),
                Rotation = new Vector3(0f, -a + Mathf.Pi * 0.5f, 0f)
            });
        }
        _effectsRoot.AddChild(ripple);
        _popups.Add(new PopupToy
        {
            Node = ripple,
            Kind = PopupKind.WaterRipple,
            Origin = ripple.Position,
            Life = life,
            MaxScale = maxRadius,
            SpinSpeed = 0.35f,
            RiseHeight = 0f
        });
    }

    private void SpawnPopUpMeadowDaisy(Vector3 worldPos)
    {
        if (!GodotObject.IsInstanceValid(_effectsRoot) || _popups.Count > 28) return;
        var flower = new Node3D { Position = _effectsRoot!.ToLocal(worldPos) };
        var r = _cellRadius;
        var petalPalette = new[] { "faf5ea", "f7d868", "f4a8c4", "a6daf4" };
        var pMat = PaperMat(petalPalette[_rng.RandiRange(0, petalPalette.Length - 1)]);
        var stemMat = PaperMat("5a944a");
        var coreMat = PaperMat("f0ba42");

        // Cute green folded paper stem + 2 tiny leaves
        flower.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = r * 0.020f, BottomRadius = r * 0.026f, Height = r * 0.28f, RadialSegments = 5 },
            MaterialOverride = stemMat,
            Position = new Vector3(0f, r * 0.14f, 0f)
        });
        foreach (var sx in new[] { -1f, 1f })
        {
            flower.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(r * 0.13f, r * 0.022f, r * 0.065f) },
                MaterialOverride = stemMat,
                Position = new Vector3(sx * r * 0.07f, r * 0.09f, 0f),
                RotationDegrees = new Vector3(0f, 0f, sx * 26f)
            });
        }
        // Blossom crown: 6 crisp origami petals + golden center!
        var head = new Node3D { Position = new Vector3(0f, r * 0.28f, 0f) };
        flower.AddChild(head);
        head.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = r * 0.062f, BottomRadius = r * 0.055f, Height = r * 0.042f, RadialSegments = 6 },
            MaterialOverride = coreMat
        });
        for (var i = 0; i < 6; i++)
        {
            var a = i * Mathf.Tau / 6f;
            head.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(r * 0.11f, r * 0.022f, r * 0.072f) },
                MaterialOverride = pMat,
                Position = new Vector3(Mathf.Cos(a) * r * 0.105f, r * 0.012f, Mathf.Sin(a) * r * 0.105f),
                Rotation = new Vector3(0f, -a, Mathf.DegToRad(14f))
            });
        }

        _effectsRoot.AddChild(flower);
        _popups.Add(new PopupToy
        {
            Node = flower,
            Kind = PopupKind.MeadowFlower,
            Origin = flower.Position,
            Life = 3.6f,
            MaxScale = 1.0f,
            SpinSpeed = 0.7f,
            RiseHeight = 0f
        });
    }

    // ─────────────────────────── 2. AMBIENT LIVING WORLD SPAWNERS ───────────────────────────

    private void ComputeBoardBounds(Node3D mapRoot)
    {
        var anchors = mapRoot.GetNodeOrNull<Node3D>("CellAnchors");
        var min = new Vector3(float.MaxValue, 0f, float.MaxValue);
        var max = new Vector3(float.MinValue, 0f, float.MinValue);
        var has = false;
        if (anchors != null)
        {
            foreach (var child in anchors.GetChildren().OfType<Node3D>())
            {
                var p = child.GlobalPosition;
                min.X = Math.Min(min.X, p.X);
                min.Z = Math.Min(min.Z, p.Z);
                max.X = Math.Max(max.X, p.X);
                max.Z = Math.Max(max.Z, p.Z);
                has = true;
            }
        }
        _boardBounds = has
            ? new Aabb(min, new Vector3(Math.Max(1f, max.X - min.X), 1f, Math.Max(1f, max.Z - min.Z)))
            : new Aabb(new Vector3(-6f, 0f, -6f), new Vector3(12f, 1f, 12f));
        _shoreZ = _boardBounds.Position.Z + _boardBounds.Size.Z * 0.30f;
    }

    private void SpawnCrystalHeartsAndOrnaments(Node3D mapRoot)
    {
        var r = _cellRadius;
        // Floating rotating Crystal Hearts above C10 (水晶帝国) & C5 (水晶城堡)!
        foreach (var (code, heightMul, scaleMul) in new[] { ("C10", 1.18f, 1.0f), ("C5", 1.28f, 0.88f) })
        {
            var anchor = mapRoot.GetNodeOrNull<Node3D>($"CellAnchors/{code}");
            if (anchor == null) continue;
            var heart = new Node3D
            {
                Name = $"CrystalHeart_{code}",
                Position = _effectsRoot!.ToLocal(anchor.GlobalPosition + Vector3.Up * (r * heightMul))
            };
            var cMat = PaperMat("8ee4ff");
            var pinkMat = PaperMat("f4b6dc");
            // Crisp faceted origami crystal heart diamond assembly
            heart.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = r * 0.11f * scaleMul, Height = r * 0.25f * scaleMul, RadialSegments = 4, Rings = 2 },
                MaterialOverride = cMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            foreach (var sx in new[] { -1f, 1f })
            {
                heart.AddChild(new MeshInstance3D
                {
                    Mesh = new SphereMesh { Radius = r * 0.068f * scaleMul, Height = r * 0.12f * scaleMul, RadialSegments = 4, Rings = 2 },
                    MaterialOverride = pinkMat,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    Position = new Vector3(sx * r * 0.055f * scaleMul, r * 0.048f * scaleMul, 0f),
                    RotationDegrees = new Vector3(0f, 0f, -sx * 24f)
                });
            }
            _effectsRoot.AddChild(heart);
            _crystalHearts.Add(new FloatingCrystalHeart
            {
                Node = heart,
                CellCode = code,
                RestPos = heart.Position,
                Phase = code == "C10" ? 0f : 2.1f,
                SparkleCooldown = 0.8f
            });
        }

        // Delicate spinning Origami Star Pinwheels & Farm Windmills above L2, F3, L7, A4 (Sweet Apple Acres), L4 (Cloudsdale)!
        foreach (var (code, hMul, hex, speed) in new[]
        {
            ("L2", 1.05f, "f6d056", 1.6f),
            ("F3", 0.96f, "f4a6c4", -1.1f),
            ("L7", 1.02f, "86daf4", 2.1f),
            ("A4", 0.88f, "e86b58", 1.35f),
            ("L4", 1.04f, "f8e274", -1.85f),
        })
        {
            var anchor = mapRoot.GetNodeOrNull<Node3D>($"CellAnchors/{code}");
            if (anchor == null) continue;
            var pin = new Node3D
            {
                Name = $"SpinningOrnament_{code}",
                Position = _effectsRoot!.ToLocal(anchor.GlobalPosition + Vector3.Up * (r * hMul))
            };
            var m = PaperMat(hex);
            var m2 = PaperMat("faf3e2");
            for (var k = 0; k < 4; k++)
            {
                var a = k * Mathf.Tau / 4f;
                pin.AddChild(new MeshInstance3D
                {
                    Mesh = new PrismMesh { Size = new Vector3(r * 0.065f, r * 0.12f, r * 0.022f) },
                    MaterialOverride = k % 2 == 0 ? m : m2,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    Position = new Vector3(Mathf.Cos(a) * r * 0.09f, 0f, Mathf.Sin(a) * r * 0.09f),
                    Rotation = new Vector3(Mathf.DegToRad(90f), -a, 0f)
                });
            }
            _effectsRoot.AddChild(pin);
            _ornaments.Add(new SpinningOrnament { Node = pin, Axis = Vector3.Up, Speed = speed });
        }
    }

    private void SpawnAmbientLandmarkEmitters(Node3D mapRoot)
    {
        var r = _cellRadius;
        void TryAdd(string code, Vector3 offset, AmbientKind kind, float interval)
        {
            var anchor = mapRoot.GetNodeOrNull<Node3D>($"CellAnchors/{code}");
            if (anchor == null) return;
            _emitters.Add(new AmbientEmitter
            {
                WorldPos = anchor.GlobalPosition + offset,
                Kind = kind,
                Interval = interval,
                Cooldown = _rng.RandfRange(0.2f, interval)
            });
        }

        TryAdd("A13", new Vector3(0f, r * 0.88f, 0f), AmbientKind.BakerySmoke, 2.3f);    // 方糖屋烘焙烟囱
        TryAdd("L7", new Vector3(r * 0.15f, r * 0.92f, 0f), AmbientKind.WeatherCloud, 2.0f); // 天气工厂造云烟囱
        TryAdd("H6", new Vector3(0f, r * 0.78f, 0f), AmbientKind.VolcanoSmoke, 1.9f);   // 巨龙之地火山口
        TryAdd("G1", new Vector3(0f, r * 0.72f, 0f), AmbientKind.VolcanoSmoke, 2.5f);   // 地狱火山/熔岩雾
        TryAdd("A2", new Vector3(0f, r * 1.05f, 0f), AmbientKind.MagicMote, 2.4f);      // 暮光城堡魔法星尘
        TryAdd("B22", new Vector3(0f, r * 0.85f, 0f), AmbientKind.MagicMote, 2.2f);     // 韵律之树魔法星尘
    }

    private void SpawnOrigamiSailboats()
    {
        var r = _cellRadius;
        var boatDefs = new[]
        {
            // West/SW turquoise bay near Appleloosa & Mount Aris
            (new Vector3(_boardBounds.Position.X - r * 3.8f, _seaY, _boardBounds.End.Z - r * 1.4f), r * 1.45f, r * 2.15f, 0.24f, "ef7a68", 0.4f),
            // East/SE turquoise bay near Baltimare & Dragon Lands
            (new Vector3(_boardBounds.End.X + r * 3.6f, _seaY, _boardBounds.End.Z - r * 0.9f), r * 1.35f, r * 1.95f, -0.22f, "6ec2e4", 2.1f),
            // Southern horizon cove below Mount Aris & Dragon Lands
            (new Vector3(_boardBounds.GetCenter().X - r * 1.5f, _seaY, _boardBounds.End.Z + r * 3.9f), r * 2.35f, r * 0.95f, 0.20f, "f2c852", 4.0f),
        };

        for (var i = 0; i < boatDefs.Length; i++)
        {
            var (center, rx, rz, angSpd, sailHex, phase) = boatDefs[i];
            var boat = new Node3D { Name = $"OrigamiSailboat_{i + 1}" };
            var mHull = PaperMat("faf5eb");
            var mTrim = PaperMat("d9c8ac");
            var mMast = PaperMat("7d5c42");
            var mSail = PaperMat(sailHex);

            // Folded paper boat hull (sleek diamond prism + inner cabin ridge)
            var hull = new MeshInstance3D
            {
                Mesh = new PrismMesh { Size = new Vector3(r * 0.26f, r * 0.14f, r * 0.56f) },
                MaterialOverride = mHull,
                Position = new Vector3(0f, r * 0.055f, 0f),
                RotationDegrees = new Vector3(0f, 0f, 180f)
            };
            boat.AddChild(hull);
            boat.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(r * 0.22f, r * 0.028f, r * 0.36f) },
                MaterialOverride = mTrim,
                Position = new Vector3(0f, r * 0.115f, 0f)
            });
            // Mast
            boat.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = r * 0.014f, BottomRadius = r * 0.018f, Height = r * 0.48f, RadialSegments = 6 },
                MaterialOverride = mMast,
                Position = new Vector3(0f, r * 0.32f, r * 0.02f)
            });
            // Crisp triangular origami mainsail + foresail!
            boat.AddChild(new MeshInstance3D
            {
                Mesh = new PrismMesh { Size = new Vector3(r * 0.028f, r * 0.36f, r * 0.28f) },
                MaterialOverride = mSail,
                Position = new Vector3(0f, r * 0.34f, -r * 0.10f),
                RotationDegrees = new Vector3(0f, 10f, 0f)
            });
            boat.AddChild(new MeshInstance3D
            {
                Mesh = new PrismMesh { Size = new Vector3(r * 0.024f, r * 0.26f, r * 0.18f) },
                MaterialOverride = mHull,
                Position = new Vector3(0f, r * 0.28f, r * 0.12f),
                RotationDegrees = new Vector3(0f, -8f, 0f)
            });
            // Fluttering miniature origami masthead pennant!
            var pennant = new Node3D
            {
                Name = "Pennant",
                Position = new Vector3(0f, r * 0.545f, r * 0.02f)
            };
            pennant.AddChild(new MeshInstance3D
            {
                Mesh = new PrismMesh { Size = new Vector3(r * 0.016f, r * 0.048f, r * 0.12f) },
                MaterialOverride = mSail,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = new Vector3(0f, 0f, -r * 0.055f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            boat.AddChild(pennant);

            _effectsRoot!.AddChild(boat);
            _sailboats.Add(new OrigamiSailboat
            {
                Root = boat,
                Pennant = pennant,
                Center = center,
                RadiusX = rx,
                RadiusZ = rz,
                Angle = phase,
                BaseAngularSpeed = angSpd,
                Phase = phase,
                WakeCooldown = 0.3f
            });
        }
        UpdateSailboats(0f);
    }

    private void SpawnOrigamiBirds(Node3D mapRoot)
    {
        var r = _cellRadius;
        var cloudsAnchor = mapRoot.GetNodeOrNull<Node3D>("CellAnchors/L8")?.GlobalPosition
            ?? new Vector3(_boardBounds.Position.X + r * 3f, 0f, _boardBounds.Position.Z + r * 4f);
        var southCoast = new Vector3(_boardBounds.GetCenter().X + r * 1.2f, 0f, _boardBounds.End.Z + r * 1.2f);

        var flockDefs = new[]
        {
            // Flock 1: 3 pastel sky-pegasus origami birds circling Cloudsdale & Rainbow Falls!
            (cloudsAnchor, r * 3.2f, r * 2.4f, r * 2.15f, 0.42f, "faf8f2", 0.0f),
            (cloudsAnchor, r * 2.8f, r * 2.1f, r * 2.35f, 0.45f, "bae6fa", 0.55f),
            (cloudsAnchor, r * 3.5f, r * 2.7f, r * 2.00f, 0.40f, "fbd4e6", 1.10f),
            // Flock 2: 3 white origami seagulls gliding over the sunny southern coast & ocean!
            (southCoast, r * 4.4f, r * 2.2f, r * 1.75f, -0.34f, "fcfaf4", 0.2f),
            (southCoast, r * 3.9f, r * 1.9f, r * 1.92f, -0.36f, "f6f0e4", 0.8f),
            (southCoast, r * 4.8f, r * 2.5f, r * 1.65f, -0.32f, "faf6ee", 1.5f),
        };

        for (var i = 0; i < flockDefs.Length; i++)
        {
            var (center, rx, rz, alt, angSpd, hex, phase) = flockDefs[i];
            var bird = new Node3D { Name = $"OrigamiBird_{i + 1}" };
            var mBody = PaperMat(hex);
            var mAccent = PaperMat(i < 3 ? "f4ce5c" : "e89860");

            // Sleek origami crane/bird fuselage (facing +Z)
            bird.AddChild(new MeshInstance3D
            {
                Mesh = new PrismMesh { Size = new Vector3(r * 0.08f, r * 0.06f, r * 0.24f) },
                MaterialOverride = mBody,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            // Tiny beak/tail accent
            bird.AddChild(new MeshInstance3D
            {
                Mesh = new PrismMesh { Size = new Vector3(r * 0.04f, r * 0.03f, r * 0.07f) },
                MaterialOverride = mAccent,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = new Vector3(0f, 0f, r * 0.14f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });

            // Articulated flapping left & right origami wings!
            var lw = new Node3D { Name = "LeftWing" };
            lw.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(r * 0.24f, r * 0.016f, r * 0.11f) },
                MaterialOverride = mBody,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = new Vector3(r * 0.12f, 0f, -r * 0.01f),
                RotationDegrees = new Vector3(0f, -12f, 0f)
            });
            bird.AddChild(lw);

            var rw = new Node3D { Name = "RightWing" };
            rw.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(r * 0.24f, r * 0.016f, r * 0.11f) },
                MaterialOverride = mBody,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = new Vector3(-r * 0.12f, 0f, -r * 0.01f),
                RotationDegrees = new Vector3(0f, 12f, 0f)
            });
            bird.AddChild(rw);

            _effectsRoot!.AddChild(bird);
            _birds.Add(new OrigamiBird
            {
                Root = bird,
                LeftWing = lw,
                RightWing = rw,
                OrbitCenter = center,
                OrbitRadiusX = rx,
                OrbitRadiusZ = rz,
                Altitude = alt,
                Angle = phase,
                BaseAngularSpeed = angSpd,
                FlapPhase = i * 1.15f
            });
        }
        UpdateBirds(0f);
    }

    private void SpawnDriftingOrigamiClouds(Node3D mapRoot)
    {
        var r = _cellRadius;
        var bMinX = _boardBounds.Position.X;
        var bMaxX = _boardBounds.End.X;
        var bMinZ = _boardBounds.Position.Z;
        var bMaxZ = _boardBounds.End.Z;
        var cX = _boardBounds.GetCenter().X;
        var cZ = _boardBounds.GetCenter().Z;

        // 7 dreamy multi-puff folded-paper sky clouds drifting lazily around the skies of Equestria!
        var cloudDefs = new[]
        {
            (new Vector3(bMinX - r * 2.2f, r * 3.15f, bMinZ + r * 2.5f), r * 2.8f, 0.14f, 1.05f, "fffdf8", 0.0f),
            (new Vector3(cX - r * 3.2f, r * 3.45f, bMinZ - r * 1.8f), r * 3.2f, 0.12f, 1.18f, "faf6f0", 1.1f),
            (new Vector3(bMaxX + r * 2.4f, r * 3.25f, bMinZ + r * 2.0f), r * 2.9f, -0.13f, 1.08f, "fff7f2", 2.2f),
            (new Vector3(bMinX - r * 3.0f, r * 2.85f, cZ + r * 2.2f), r * 2.4f, 0.15f, 0.95f, "f8faff", 3.3f),
            (new Vector3(bMaxX + r * 3.1f, r * 2.90f, cZ + r * 1.4f), r * 2.6f, -0.14f, 1.00f, "fffaf2", 4.1f),
            (new Vector3(cX + r * 1.8f, r * 3.35f, bMaxZ + r * 2.8f), r * 3.1f, 0.11f, 1.12f, "faf8f4", 5.0f),
            (new Vector3(cX - r * 4.2f, r * 3.05f, bMaxZ + r * 2.1f), r * 2.5f, 0.13f, 0.92f, "fff6fa", 5.8f),
        };

        for (var i = 0; i < cloudDefs.Length; i++)
        {
            var (origin, span, speed, scaleMul, hex, phase) = cloudDefs[i];
            var cloud = new Node3D { Name = $"OrigamiSkyCloud_{i + 1}" };
            var mat = PaperMat(hex);
            var puffSpecs = new[]
            {
                (Vector3.Zero, 0.34f, 0.24f),
                (new Vector3(-0.30f, -0.04f, 0.06f), 0.26f, 0.19f),
                (new Vector3(0.32f, -0.03f, -0.04f), 0.27f, 0.20f),
                (new Vector3(-0.10f, 0.08f, -0.14f), 0.22f, 0.18f),
                (new Vector3(0.14f, 0.06f, 0.14f), 0.21f, 0.16f),
            };
            foreach (var (off, rad, ht) in puffSpecs)
            {
                cloud.AddChild(new MeshInstance3D
                {
                    Mesh = new SphereMesh { Radius = r * rad * scaleMul, Height = r * ht * 2f * scaleMul, RadialSegments = 6, Rings = 4 },
                    MaterialOverride = mat,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    Position = off * (r * scaleMul)
                });
            }
            _effectsRoot!.AddChild(cloud);
            _clouds.Add(new OrigamiCloud
            {
                Root = cloud,
                Origin = origin,
                DriftSpan = span,
                DriftSpeed = speed,
                Phase = phase,
                BobAmp = r * 0.10f
            });
        }
        AdvanceClouds(0f);
    }

    private void SpawnOrigamiButterflies(Node3D mapRoot)
    {
        var r = _cellRadius;
        // 4 delicate pastel origami butterflies fluttering exclusively around Fluttershy's Cottage (A18 / 柔柔小屋)!
        var gardenSpecs = new[]
        {
            ("A18", "f8dc62", "f498b8", 0.56f, 0.44f, 0.58f, 0.92f, 0.0f),
            ("A18", "f6a6c8", "fae278", 0.48f, 0.52f, 0.66f, 1.05f, 1.7f),
            ("A18", "94e0fc", "faf5e8", 0.60f, 0.40f, 0.72f, 0.88f, 3.4f),
            ("A18", "c8a2f6", "f8dc62", 0.52f, 0.48f, 0.62f, 0.98f, 4.9f),
        };

        for (var i = 0; i < gardenSpecs.Length; i++)
        {
            var (code, wingHex, accentHex, rxMul, rzMul, altMul, spd, phase) = gardenSpecs[i];
            var anchor = mapRoot.GetNodeOrNull<Node3D>($"CellAnchors/{code}");
            if (anchor == null) continue;
            var bf = new Node3D { Name = $"OrigamiButterfly_{i + 1}" };
            var mWing = PaperMat(wingHex);
            var mAcc = PaperMat(accentHex);

            var lw = new Node3D { Name = "LeftWing" };
            lw.AddChild(new MeshInstance3D
            {
                Mesh = new PrismMesh { Size = new Vector3(r * 0.088f, r * 0.075f, r * 0.012f) },
                MaterialOverride = mWing,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = new Vector3(r * 0.044f, 0f, r * 0.014f),
                RotationDegrees = new Vector3(90f, 0f, -15f)
            });
            lw.AddChild(new MeshInstance3D
            {
                Mesh = new PrismMesh { Size = new Vector3(r * 0.064f, r * 0.056f, r * 0.010f) },
                MaterialOverride = mAcc,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = new Vector3(r * 0.032f, 0f, -r * 0.026f),
                RotationDegrees = new Vector3(90f, 0f, -160f)
            });
            bf.AddChild(lw);

            var rw = new Node3D { Name = "RightWing" };
            rw.AddChild(new MeshInstance3D
            {
                Mesh = new PrismMesh { Size = new Vector3(r * 0.088f, r * 0.075f, r * 0.012f) },
                MaterialOverride = mWing,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = new Vector3(-r * 0.044f, 0f, r * 0.014f),
                RotationDegrees = new Vector3(90f, 0f, 15f)
            });
            rw.AddChild(new MeshInstance3D
            {
                Mesh = new PrismMesh { Size = new Vector3(r * 0.064f, r * 0.056f, r * 0.010f) },
                MaterialOverride = mAcc,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = new Vector3(-r * 0.032f, 0f, -r * 0.026f),
                RotationDegrees = new Vector3(90f, 0f, 160f)
            });
            bf.AddChild(rw);

            _effectsRoot!.AddChild(bf);
            _butterflies.Add(new OrigamiButterfly
            {
                Root = bf,
                LeftWing = lw,
                RightWing = rw,
                Anchor = anchor.GlobalPosition,
                RadiusX = r * rxMul,
                RadiusZ = r * rzMul,
                Altitude = r * altMul,
                Speed = spd,
                Phase = phase,
                FlapSpeed = 16.5f + (i % 3) * 2.2f
            });
        }
        AdvanceButterflies(0f);
    }

    private void SpawnCoastalWaveCrests()
    {
        var r = _cellRadius;
        // 6 gentle gliding folded-paper sea foam crests lapping toward Equestria's sunny beaches!
        var waveDefs = new[]
        {
            (new Vector3(_boardBounds.Position.X - r * 2.6f, _seaY + r * 0.022f, _boardBounds.End.Z - r * 0.5f), new Vector3(1f, 0f, -0.25f).Normalized(), r * 0.85f, 0.42f, 0.0f),
            (new Vector3(_boardBounds.Position.X - r * 1.4f, _seaY + r * 0.022f, _boardBounds.End.Z + r * 2.4f), new Vector3(0.25f, 0f, -1f).Normalized(), r * 0.90f, 0.38f, 1.4f),
            (new Vector3(_boardBounds.GetCenter().X - r * 0.8f, _seaY + r * 0.022f, _boardBounds.End.Z + r * 2.8f), new Vector3(0f, 0f, -1f).Normalized(), r * 0.95f, 0.40f, 2.7f),
            (new Vector3(_boardBounds.GetCenter().X + r * 2.4f, _seaY + r * 0.022f, _boardBounds.End.Z + r * 2.5f), new Vector3(-0.2f, 0f, -1f).Normalized(), r * 0.90f, 0.36f, 4.1f),
            (new Vector3(_boardBounds.End.X + r * 2.5f, _seaY + r * 0.022f, _boardBounds.End.Z - r * 0.3f), new Vector3(-1f, 0f, -0.2f).Normalized(), r * 0.85f, 0.44f, 5.2f),
            (new Vector3(_boardBounds.End.X + r * 3.1f, _seaY + r * 0.022f, _boardBounds.GetCenter().Z + r * 2.0f), new Vector3(-1f, 0f, 0.1f).Normalized(), r * 0.80f, 0.39f, 0.8f),
        };

        var foamMat = PaperMat("eef9fc");
        for (var i = 0; i < waveDefs.Length; i++)
        {
            var (pos, dir, span, spd, phase) = waveDefs[i];
            var crest = new Node3D { Name = $"CoastalWaveCrest_{i + 1}" };
            // 3 staggered origami chevron foam bars forming a crisp stylized paper wave!
            foreach (var (ox, oz, wMul) in new[] { (0f, 0f, 1.0f), (-0.42f, -0.06f, 0.62f), (0.42f, -0.06f, 0.62f) })
            {
                crest.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(r * 0.52f * wMul, r * 0.022f, r * 0.055f) },
                    MaterialOverride = foamMat,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    Position = new Vector3(ox * r, 0f, oz * r)
                });
            }
            crest.Rotation = new Vector3(0f, Mathf.Atan2(dir.X, dir.Z), 0f);
            _effectsRoot!.AddChild(crest);
            _waveCrests.Add(new CoastalWaveCrest
            {
                Node = crest,
                BasePos = pos,
                TravelDir = dir,
                TravelSpan = span,
                Speed = spd,
                Phase = phase
            });
        }
        AdvanceCoastalWaveCrests(0f);
    }

    // ─────────────────────────── 3. TRAINS & BALLOONS ───────────────────────────

    private void StartBounce(Node3D target, float duration, float strength, bool isBalloon)
    {
        var id = target.GetInstanceId();
        if (_bounces.TryGetValue(id, out var existing))
        {
            existing.Elapsed = 0f;
            existing.Duration = duration;
            existing.Strength = strength;
            return;
        }
        _bounces[id] = new BounceState
        {
            Target = target,
            Rest = target.Transform,
            Elapsed = 0f,
            Duration = duration,
            Strength = strength,
            IsBalloon = isBalloon
        };
    }

    private void CollectBalloons(Node node)
    {
        if (node is Node3D n3
            && n3.HasMeta("source_drift_amplitude")
            && n3.Name.ToString().Contains("Balloon", StringComparison.OrdinalIgnoreCase))
        {
            _balloons.Add(n3);
        }
        foreach (var child in node.GetChildren()) CollectBalloons(child);
    }

    private void SpawnTrainsFromBakedRoutes(Node3D mapRoot)
    {
        var railNode = mapRoot.GetNodeOrNull<Node3D>("BoardVisual/Railways/ReferenceRailDraft");
        if (railNode == null || !railNode.HasMeta("train_routes_json")) return;

        List<TrainRouteData>? routes;
        try
        {
            routes = JsonSerializer.Deserialize<List<TrainRouteData>>(
                railNode.GetMeta("train_routes_json").AsString(),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch
        {
            return;
        }

        if (routes == null || routes.Count == 0) return;

        // Two iconic 4-car MLP Friendship Express consists:
        //   1. Classic Ponyville Friendship Express (Strawberry-Pink/Gold/Purple Loco + Crystal Coal Tender + Lavender & Mint-Aqua Arched Coaches)
        //   2. Crystal Empire / Canterlot Royal Express (Sky-Blue/Gold/Violet Loco + Tender + Golden-Cream & Sky-Blue Coaches)
        var consists = new[]
        {
            ("loco_classic", "tender_classic", "coach_lavender", "coach_aqua",
                ("ea76aa", "8d58be", "f5cd4e", "b78ce8", "7bd6ce")),
            ("loco_crystal", "tender_crystal", "coach_cream", "coach_sky",
                ("82c4ee", "e468a4", "f5cd4e", "fae08c", "94c4f4")),
        };

        for (var i = 0; i < Math.Min(routes.Count, 2); i++)
        {
            var r = routes[i];
            if (r.Points == null || r.Points.Length < 4) continue;
            var pts = r.Points.Select(a => new Vector3(a[0], a[1], a[2])).ToArray();
            var cum = new float[pts.Length];
            var total = 0f;
            for (var k = 1; k < pts.Length; k++)
            {
                total += pts[k - 1].DistanceTo(pts[k]);
                cum[k] = total;
            }
            if (total < 1.0f) continue;

            var stationPositions = new List<Vector3>();
            foreach (var stCode in r.Stations ?? [])
            {
                var stAnchor = mapRoot.GetNodeOrNull<Node3D>($"CellAnchors/{stCode}");
                if (stAnchor != null) stationPositions.Add(stAnchor.GlobalPosition);
            }

            var c = consists[i % consists.Length];
            var train = BuildOrigamiTrain($"OrigamiExpress_{i + 1}", pts, cum, total, stationPositions,
                (c.Item1, c.Item2, c.Item3, c.Item4), c.Item5,
                startFraction: i == 0 ? 0.08f : 0.42f,
                baseSpeed: _cellRadius * (i == 0 ? 1.15f : 1.05f));
            _trains.Add(train);
        }
        UpdateTrainTransforms();
    }

    private const string FriendshipExpressAssetDir = "res://assets/art/models/origami/friendship-express";

    private Node3D? TryInstantiateTrainCarGlb(string carAssetName, float trainScale)
    {
        var path = $"{FriendshipExpressAssetDir}/{carAssetName}.glb";
        if (!ResourceLoader.Exists(path)) return null;
        var scene = GD.Load<PackedScene>(path);
        if (scene == null) return null;
        if (scene.Instantiate() is not Node3D inst) return null;

        inst.Name = carAssetName;
        inst.Scale = Vector3.One * trainScale;
        ApplyOrigamiVertexColorMaterials(inst);
        return inst;
    }

    private static void ApplyOrigamiVertexColorMaterials(Node node)
    {
        if (node is MeshInstance3D mi && mi.Mesh != null)
        {
            mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.On;
            var mat = new StandardMaterial3D
            {
                AlbedoColor = Colors.White,
                VertexColorUseAsAlbedo = true,
                Roughness = 0.86f,
                Metallic = 0.0f,
                MetallicSpecular = 0.16f,
            };
            mi.MaterialOverride = mat;
        }
        foreach (var child in node.GetChildren())
            ApplyOrigamiVertexColorMaterials(child);
    }

    private OrigamiTrain BuildOrigamiTrain(
        string name,
        Vector3[] pts,
        float[] cum,
        float total,
        List<Vector3> stationAnchors,
        (string Loco, string Tender, string Coach1, string Coach2) glbCars,
        (string Boiler, string Roof, string Gold, string CoachA, string CoachB) pal,
        float startFraction,
        float baseSpeed)
    {
        var root = new Node3D { Name = name };
        _effectsRoot!.AddChild(root);

        var r = _cellRadius;
        var trainScale = r * 0.40f;

        var loco = new Node3D { Name = "Locomotive" };
        root.AddChild(loco);
        Node3D chimneyTip;
        Node3D? caboosePennant = null;
        var carriages = new List<Node3D>();
        float[] carriageOffsets;

        var locoGlb = TryInstantiateTrainCarGlb(glbCars.Loco, trainScale);
        var tenderGlb = TryInstantiateTrainCarGlb(glbCars.Tender, trainScale);
        var coach1Glb = TryInstantiateTrainCarGlb(glbCars.Coach1, trainScale);
        var coach2Glb = TryInstantiateTrainCarGlb(glbCars.Coach2, trainScale);

        if (locoGlb != null && tenderGlb != null && coach1Glb != null && coach2Glb != null)
        {
            // Show-accurate v2 4-car MLP Friendship Express origami GLB consist!
            loco.AddChild(locoGlb);
            // Flared funnel opening sits at Blender (0, -0.32, 0.772) -> Godot (0, 0.78, +0.32)
            chimneyTip = new Node3D
            {
                Name = "ChimneyTip",
                Position = new Vector3(0f, 0.785f * trainScale, 0.32f * trainScale)
            };
            loco.AddChild(chimneyTip);

            var trailing = new (string Name, Node3D Glb)[]
            {
                ("Tender", tenderGlb),
                ("Carriage_1", coach1Glb),
                ("Carriage_2", coach2Glb),
            };
            foreach (var (carName, glb) in trailing)
            {
                var car = new Node3D { Name = carName };
                car.AddChild(glb);
                root.AddChild(car);
                carriages.Add(car);
            }

            // Cute fluttering origami pennant atop the Caboose observation cupola spire!
            caboosePennant = new Node3D
            {
                Name = "CaboosePennant",
                Position = new Vector3(0f, 0.955f * trainScale, 0.035f * trainScale)
            };
            caboosePennant.AddChild(new MeshInstance3D
            {
                Mesh = new PrismMesh { Size = new Vector3(0.025f * trainScale, 0.095f * trainScale, 0.19f * trainScale) },
                MaterialOverride = PaperMat(pal.Gold),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = new Vector3(0f, 0f, -0.09f * trainScale),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            carriages[^1].AddChild(caboosePennant);

            // Exact v2 coupler-to-coupler arc-length offsets behind Locomotive center
            carriageOffsets =
            [
                0.83f * trainScale,
                1.72f * trainScale,
                2.82f * trainScale,
            ];
        }
        else
        {
            locoGlb?.QueueFree();
            tenderGlb?.QueueFree();
            coach1Glb?.QueueFree();
            coach2Glb?.QueueFree();

            // Procedural fallback (used only if GLB assets are unavailable)
            var mBoiler = PaperMat(pal.Boiler);
            var mRoof = PaperMat(pal.Roof);
            var mGold = PaperMat(pal.Gold);
            var mCream = PaperMat("f6ecd6");
            var mWheel = PaperMat("4b3c34");
            var mCoachA = PaperMat(pal.CoachA);
            var mCoachB = PaperMat(pal.CoachB);

            AddBox(loco, new Vector3(r * 0.145f, r * 0.036f, r * 0.30f), new Vector3(0, r * 0.040f, 0), mWheel);
            loco.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = r * 0.062f, BottomRadius = r * 0.064f, Height = r * 0.18f, RadialSegments = 8 },
                MaterialOverride = mBoiler,
                Position = new Vector3(0, r * 0.105f, r * 0.045f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            loco.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = r * 0.030f, BottomRadius = r * 0.018f, Height = r * 0.095f, RadialSegments = 6 },
                MaterialOverride = mGold,
                Position = new Vector3(0, r * 0.185f, r * 0.095f)
            });
            chimneyTip = new Node3D { Name = "ChimneyTip", Position = new Vector3(0, r * 0.245f, r * 0.095f) };
            loco.AddChild(chimneyTip);

            AddBox(loco, new Vector3(r * 0.155f, r * 0.135f, r * 0.125f), new Vector3(0, r * 0.125f, -r * 0.088f), mCream);
            AddBox(loco, new Vector3(r * 0.185f, r * 0.026f, r * 0.155f), new Vector3(0, r * 0.205f, -r * 0.088f), mRoof);
            AddWheelPairs(loco, r, new[] { -r * 0.09f, r * 0.01f, r * 0.10f }, mWheel);

            foreach (var (idx, cMat) in new[] { (1, mCoachA), (2, mCoachB) })
            {
                var car = new Node3D { Name = $"Carriage_{idx}" };
                root.AddChild(car);
                AddBox(car, new Vector3(r * 0.138f, r * 0.030f, r * 0.25f), new Vector3(0, r * 0.038f, 0), mWheel);
                AddBox(car, new Vector3(r * 0.145f, r * 0.115f, r * 0.23f), new Vector3(0, r * 0.112f, 0), cMat);
                AddBox(car, new Vector3(r * 0.168f, r * 0.024f, r * 0.255f), new Vector3(0, r * 0.180f, 0), mRoof);
                AddWheelPairs(car, r, new[] { -r * 0.075f, r * 0.075f }, mWheel);
                carriages.Add(car);
            }
            carriageOffsets = [r * 0.34f, r * 0.68f];
        }

        return new OrigamiTrain
        {
            Root = root,
            Locomotive = loco,
            ChimneyTip = chimneyTip,
            CaboosePennant = caboosePennant,
            Carriages = carriages,
            CarriageOffsets = carriageOffsets,
            Points = pts,
            CumLengths = cum,
            TotalLength = total,
            StationAnchors = stationAnchors,
            Distance = total * startFraction,
            BaseSpeed = baseSpeed,
            PuffCooldown = 0.25f
        };
    }

    private static void AddBox(Node3D parent, Vector3 size, Vector3 pos, Material mat)
    {
        parent.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = mat, Position = pos });
    }

    private static void AddWheelPairs(Node3D parent, float r, float[] zs, Material mat)
    {
        var wheelMesh = new CylinderMesh { TopRadius = r * 0.032f, BottomRadius = r * 0.032f, Height = r * 0.018f, RadialSegments = 8 };
        foreach (var z in zs)
            foreach (var sx in new[] { -1f, 1f })
                parent.AddChild(new MeshInstance3D
                {
                    Mesh = wheelMesh,
                    MaterialOverride = mat,
                    Position = new Vector3(sx * r * 0.068f, r * 0.028f, z),
                    RotationDegrees = new Vector3(0f, 0f, 90f)
                });
    }

    // ─────────────────────────── 4. PER-FRAME ANIMATION UPDATES ───────────────────────────

    private void AdvanceCombos(float dt)
    {
        if (_cellCombos.Count == 0) return;
        var keys = _cellCombos.Keys.ToArray();
        foreach (var k in keys)
        {
            var (cnt, timer) = _cellCombos[k];
            timer -= dt;
            if (timer <= 0f) _cellCombos.Remove(k);
            else _cellCombos[k] = (cnt, timer);
        }
    }

    private void AdvanceTrains(float dt)
    {
        foreach (var train in _trains)
        {
            if (train.ComboResetTimer > 0f) train.ComboResetTimer = Math.Max(0f, train.ComboResetTimer - dt);
            if (train.RainbowSteamTimer > 0f) train.RainbowSteamTimer = Math.Max(0f, train.RainbowSteamTimer - dt);
            if (train.StationWhistleCooldown > 0f) train.StationWhistleCooldown = Math.Max(0f, train.StationWhistleCooldown - dt);

            var targetSpeedMul = 1.0f;
            if (train.BoostTimer > 0f)
            {
                train.BoostTimer = Math.Max(0f, train.BoostTimer - dt);
                targetSpeedMul = 1.0f + 1.55f * Math.Min(1f, train.BoostTimer / 0.6f);
            }
            else
            {
                // Smooth realistic station deceleration & cheerful double-puff arrival whistle!
                var nearStation = train.StationAnchors.Any(s =>
                    new Vector2(train.WorldPosition.X - s.X, train.WorldPosition.Z - s.Z).Length() < _cellRadius * 0.90f);
                if (nearStation)
                {
                    targetSpeedMul = 0.56f;
                    if (train.StationWhistleCooldown <= 0f && GodotObject.IsInstanceValid(train.ChimneyTip))
                    {
                        train.StationWhistleCooldown = 3.8f;
                        SpawnSingleSteamPuff(train.ChimneyTip.GlobalPosition, big: true, rainbow: false);
                        SpawnSingleSteamPuff(train.ChimneyTip.GlobalPosition + Vector3.Up * (_cellRadius * 0.06f), big: false, rainbow: false);
                    }
                }
            }

            // Smooth springy speed transition (no abrupt jumps!)
            train.CurrentSpeedMul = Mathf.Lerp(train.CurrentSpeedMul, targetSpeedMul, Math.Min(1f, dt * 4.5f));

            if (train.HopTimer > 0f) train.HopTimer = Math.Max(0f, train.HopTimer - dt);
            train.Distance = (train.Distance + train.BaseSpeed * train.CurrentSpeedMul * dt) % train.TotalLength;

            train.PuffCooldown -= dt * (train.BoostTimer > 0f ? 3.2f : Math.Max(0.75f, train.CurrentSpeedMul));
            if (train.PuffCooldown <= 0f)
            {
                train.PuffCooldown = 0.44f;
                if (GodotObject.IsInstanceValid(train.ChimneyTip))
                    SpawnSingleSteamPuff(train.ChimneyTip.GlobalPosition, big: train.BoostTimer > 0f, rainbow: train.RainbowSteamTimer > 0f);
            }
        }
        UpdateTrainTransforms();
    }

    private void UpdateTrainTransforms()
    {
        var t = (float)_clock;
        foreach (var train in _trains)
        {
            if (!GodotObject.IsInstanceValid(train.Locomotive)) continue;

            // Wave-relay hop across all 4 cars: loco -> tender -> coach 1 -> coach 2!
            var hopElapsed = train.HopTimer > 0f ? (0.78f - train.HopTimer) / 0.78f : -1f;
            (float HopY, Vector3 Scale) EvalWaveHop(float delay)
            {
                if (hopElapsed < 0f) return (0f, Vector3.One);
                var u = (hopElapsed - delay) / 0.52f;
                if (u <= 0f || u >= 1f) return (0f, Vector3.One);
                var hy = Mathf.Sin(u * Mathf.Pi) * _cellRadius * 0.16f;
                var sy = 1f + Mathf.Sin(u * Mathf.Tau) * 0.18f;
                var sxz = 1f / Mathf.Sqrt(Math.Max(0.65f, sy));
                return (hy, new Vector3(sxz, sy, sxz));
            }

            var (locoHopY, locoScale) = EvalWaveHop(0f);
            var (pos, dir, pitch, bank) = SampleLoopKinematics(train.Points, train.CumLengths, train.TotalLength, train.Distance);
            var chugBob = Mathf.Abs(Mathf.Sin(train.Distance * 16f)) * _cellRadius * 0.008f;
            var chugSway = Mathf.Sin(train.Distance * 8f) * Mathf.DegToRad(1.4f);
            var yaw = Mathf.Atan2(dir.X, dir.Z);
            train.Locomotive.Transform = new Transform3D(
                (new Basis(Vector3.Up, yaw) * Basis.FromEuler(new Vector3(pitch, 0f, bank + chugSway))).Scaled(locoScale),
                pos + Vector3.Up * (locoHopY + chugBob));
            train.WorldPosition = train.Locomotive.GlobalPosition;

            for (var i = 0; i < train.Carriages.Count; i++)
            {
                var car = train.Carriages[i];
                if (!GodotObject.IsInstanceValid(car)) continue;
                var (carHopY, carScale) = EvalWaveHop(0.14f * (i + 1));
                var offset = i < train.CarriageOffsets.Length ? train.CarriageOffsets[i] : _cellRadius * 0.34f * (i + 1);
                var cDist = train.Distance - offset;
                if (cDist < 0f) cDist += train.TotalLength;
                var (cPos, cDir, cPitch, cBank) = SampleLoopKinematics(train.Points, train.CumLengths, train.TotalLength, cDist);
                var cYaw = Mathf.Atan2(cDir.X, cDir.Z);
                var cBob = Mathf.Abs(Mathf.Sin((cDist + i * 0.3f) * 16f)) * _cellRadius * 0.006f;
                var cSway = Mathf.Sin((cDist + i * 0.5f) * 8f) * Mathf.DegToRad(1.6f);
                car.Transform = new Transform3D(
                    (new Basis(Vector3.Up, cYaw) * Basis.FromEuler(new Vector3(cPitch, 0f, cBank + cSway))).Scaled(carScale),
                    cPos + Vector3.Up * (carHopY + cBob));
            }

            if (GodotObject.IsInstanceValid(train.CaboosePennant))
            {
                var flutter = Mathf.Sin(t * (9.5f + 5.0f * train.CurrentSpeedMul)) * Mathf.DegToRad(18f);
                train.CaboosePennant!.Rotation = new Vector3(0f, flutter, 0f);
            }
        }
    }

    private void AdvanceCrystalHeartsAndOrnaments(float dt)
    {
        var t = (float)_clock;
        foreach (var h in _crystalHearts)
        {
            if (!GodotObject.IsInstanceValid(h.Node)) continue;
            var spinMul = 1.0f;
            var scalePulse = 1.0f;
            if (h.SpinBoostTimer > 0f)
            {
                h.SpinBoostTimer = Math.Max(0f, h.SpinBoostTimer - dt);
                spinMul = 1f + 5.5f * Math.Min(1f, h.SpinBoostTimer / 0.8f);
                scalePulse = 1f + Mathf.Sin(t * 14f) * 0.12f * Math.Min(1f, h.SpinBoostTimer);
            }
            h.Node.RotateY(dt * 1.15f * spinMul);
            var bob = Mathf.Sin(t * 2.1f + h.Phase) * _cellRadius * 0.075f;
            h.Node.Position = h.RestPos + Vector3.Up * bob;
            h.Node.Scale = Vector3.One * scalePulse;

            h.SparkleCooldown -= dt * (h.SpinBoostTimer > 0f ? 3.5f : 1.0f);
            if (h.SparkleCooldown <= 0f)
            {
                h.SparkleCooldown = 1.55f;
                SpawnAmbientParticle(h.Node.GlobalPosition, AmbientKind.MagicMote);
            }
        }

        foreach (var o in _ornaments)
        {
            if (GodotObject.IsInstanceValid(o.Node))
                o.Node.Rotate(o.Axis, dt * o.Speed);
        }
    }

    private void AdvanceAmbientEmitters(float dt)
    {
        foreach (var e in _emitters)
        {
            e.Cooldown -= dt;
            if (e.Cooldown <= 0f)
            {
                e.Cooldown = e.Interval * _rng.RandfRange(0.75f, 1.30f);
                SpawnAmbientParticle(e.WorldPos, e.Kind);
            }
        }
    }

    private void SpawnAmbientParticle(Vector3 worldPos, AmbientKind kind)
    {
        if (_particles.Count > 140 || !GodotObject.IsInstanceValid(_effectsRoot)) return;
        var r = _cellRadius;
        string hex;
        Mesh? mesh;
        float upMin, upMax, s0, s1, life;

        switch (kind)
        {
            case AmbientKind.BakerySmoke:
                hex = _rng.Randf() > 0.4f ? "fff2f5" : "fcf4e4";
                mesh = _cloudMesh;
                upMin = 0.24f; upMax = 0.38f; s0 = 0.032f; s1 = 0.088f; life = 1.65f;
                break;
            case AmbientKind.WeatherCloud:
                var cloudCols = new[] { "faf8f4", "bae4fa", "f8cde0", "f8e898" };
                hex = cloudCols[_rng.RandiRange(0, cloudCols.Length - 1)];
                mesh = _cloudMesh;
                upMin = 0.28f; upMax = 0.44f; s0 = 0.040f; s1 = 0.105f; life = 1.85f;
                break;
            case AmbientKind.VolcanoSmoke:
                var isEmber = _rng.Randf() < 0.30f;
                hex = isEmber ? "f29a3e" : "7c757e";
                mesh = isEmber ? _diamondMesh : _cloudMesh;
                upMin = isEmber ? 0.42f : 0.26f; upMax = isEmber ? 0.68f : 0.42f;
                s0 = isEmber ? 0.030f : 0.042f; s1 = isEmber ? 0.040f : 0.115f; life = isEmber ? 1.2f : 1.95f;
                break;
            default: // MagicMote
                hex = _rng.Randf() > 0.5f ? "fae078" : "9ae0fc";
                mesh = _starMesh;
                upMin = 0.22f; upMax = 0.38f; s0 = 0.028f; s1 = 0.048f; life = 1.55f;
                break;
        }

        var node = new MeshInstance3D
        {
            Mesh = mesh,
            MaterialOverride = PaperMat(hex),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Position = _effectsRoot!.ToLocal(worldPos + new Vector3(_rng.RandfRange(-0.10f, 0.10f) * r, 0f, _rng.RandfRange(-0.10f, 0.10f) * r))
        };
        _effectsRoot.AddChild(node);
        _particles.Add(new OrigamiParticle
        {
            Node = node,
            Velocity = new Vector3(_rng.RandfRange(-0.08f, 0.08f) * r, _rng.RandfRange(upMin, upMax) * r, _rng.RandfRange(-0.08f, 0.08f) * r),
            Spin = new Vector3(_rng.RandfRange(-1.8f, 1.8f), _rng.RandfRange(-2.5f, 2.5f), _rng.RandfRange(-1.8f, 1.8f)),
            Gravity = 0.04f * r,
            Drag = 0.55f,
            Life = life,
            StartScale = r * s0,
            EndScale = r * s1
        });
    }

    private void AdvanceSailboats(float dt)
    {
        foreach (var b in _sailboats)
        {
            var mul = 1.0f;
            if (b.BoostTimer > 0f)
            {
                b.BoostTimer = Math.Max(0f, b.BoostTimer - dt);
                mul = 1f + 1.8f * Math.Min(1f, b.BoostTimer / 0.6f);
            }
            if (b.HopTimer > 0f) b.HopTimer = Math.Max(0f, b.HopTimer - dt);
            b.Angle += b.BaseAngularSpeed * mul * dt;

            b.WakeCooldown -= dt * mul;
            if (b.WakeCooldown <= 0f)
            {
                b.WakeCooldown = 0.95f;
                SpawnWaterRipple(new Vector3(b.WorldPosition.X, _seaY + _cellRadius * 0.018f, b.WorldPosition.Z), 0.75f, _cellRadius * 0.45f);
            }
        }
        UpdateSailboats(dt);
    }

    private void UpdateSailboats(float dt)
    {
        var t = (float)_clock;
        foreach (var b in _sailboats)
        {
            if (!GodotObject.IsInstanceValid(b.Root)) continue;
            var x = b.Center.X + Mathf.Cos(b.Angle) * b.RadiusX;
            var z = b.Center.Z + Mathf.Sin(b.Angle) * b.RadiusZ;
            var dx = -Mathf.Sin(b.Angle) * b.RadiusX * Math.Sign(b.BaseAngularSpeed);
            var dz = Mathf.Cos(b.Angle) * b.RadiusZ * Math.Sign(b.BaseAngularSpeed);
            var yaw = Mathf.Atan2(dx, dz);

            var bob = Mathf.Sin(t * 2.2f + b.Phase) * _cellRadius * 0.025f;
            var roll = Mathf.Sin(t * 1.9f + b.Phase) * Mathf.DegToRad(5.5f);
            var pitch = Mathf.Cos(t * 2.4f + b.Phase) * Mathf.DegToRad(3.2f);
            var hopY = 0f;
            if (b.HopTimer > 0f)
            {
                var u = 1f - b.HopTimer / 0.48f;
                hopY = Mathf.Sin(u * Mathf.Pi) * _cellRadius * 0.18f;
                pitch -= Mathf.Sin(u * Mathf.Tau) * Mathf.DegToRad(14f);
            }
            b.Root.Transform = new Transform3D(
                new Basis(Vector3.Up, yaw) * Basis.FromEuler(new Vector3(pitch, 0f, roll)),
                _effectsRoot!.ToLocal(new Vector3(x, _seaY + bob + hopY, z)));
            b.WorldPosition = b.Root.GlobalPosition;
            if (GodotObject.IsInstanceValid(b.Pennant))
            {
                b.Pennant!.Rotation = new Vector3(0f, Mathf.Sin(t * 7.5f + b.Phase * 2f) * Mathf.DegToRad(22f), 0f);
            }
        }
    }

    private void AdvanceBirds(float dt)
    {
        foreach (var bird in _birds)
        {
            var mul = 1.0f;
            if (bird.BoostTimer > 0f)
            {
                bird.BoostTimer = Math.Max(0f, bird.BoostTimer - dt);
                mul = 1f + 1.5f * Math.Min(1f, bird.BoostTimer / 0.6f);
                bird.TrailCooldown -= dt;
                if (bird.TrailCooldown <= 0f)
                {
                    bird.TrailCooldown = 0.08f;
                    SpawnSingleSteamPuff(bird.WorldPosition, big: false, rainbow: true);
                }
            }
            if (bird.RollTimer > 0f) bird.RollTimer = Math.Max(0f, bird.RollTimer - dt);
            bird.Angle += bird.BaseAngularSpeed * mul * dt;
            bird.FlapPhase += dt * (bird.BoostTimer > 0f ? 15f : 8.5f);
        }
        UpdateBirds(dt);
    }

    private void UpdateBirds(float dt)
    {
        var t = (float)_clock;
        foreach (var bird in _birds)
        {
            if (!GodotObject.IsInstanceValid(bird.Root)) continue;
            var x = bird.OrbitCenter.X + Mathf.Cos(bird.Angle) * bird.OrbitRadiusX;
            var z = bird.OrbitCenter.Z + Mathf.Sin(bird.Angle) * bird.OrbitRadiusZ;
            var dx = -Mathf.Sin(bird.Angle) * bird.OrbitRadiusX * Math.Sign(bird.BaseAngularSpeed);
            var dz = Mathf.Cos(bird.Angle) * bird.OrbitRadiusZ * Math.Sign(bird.BaseAngularSpeed);
            var yaw = Mathf.Atan2(dx, dz);
            var y = bird.Altitude + Mathf.Sin(t * 1.6f + bird.FlapPhase * 0.1f) * _cellRadius * 0.14f;

            var bank = -Math.Sign(bird.BaseAngularSpeed) * Mathf.DegToRad(14f);
            if (bird.RollTimer > 0f)
            {
                var u = 1f - bird.RollTimer / 0.65f;
                bank += u * Mathf.Tau;
            }
            bird.Root.Transform = new Transform3D(
                new Basis(Vector3.Up, yaw) * new Basis(Vector3.Forward, bank),
                _effectsRoot!.ToLocal(new Vector3(x, y, z)));
            bird.WorldPosition = bird.Root.GlobalPosition;

            // Natural asymmetric origami wingbeat: crisp downstroke + buoyant glide!
            var s1 = Mathf.Sin(bird.FlapPhase);
            var flap = (s1 + 0.25f * Mathf.Sin(bird.FlapPhase * 2f)) * Mathf.DegToRad(32f);
            bird.LeftWing.Rotation = new Vector3(0f, 0f, flap);
            bird.RightWing.Rotation = new Vector3(0f, 0f, -flap);
        }
    }

    private void AdvanceClouds(float dt)
    {
        var t = (float)_clock;
        foreach (var c in _clouds)
        {
            if (!GodotObject.IsInstanceValid(c.Root)) continue;
            var bounceScale = Vector3.One;
            var bounceY = 0f;
            if (c.BounceTimer > 0f)
            {
                c.BounceTimer = Math.Max(0f, c.BounceTimer - dt);
                var u = 1f - c.BounceTimer / 0.72f;
                var osc = Mathf.Sin(u * Mathf.Tau * 1.5f) * Mathf.Exp(-3.2f * u);
                var sy = 1f + osc * 0.22f;
                var sxz = 1f / Mathf.Sqrt(Math.Max(0.70f, sy));
                bounceScale = new Vector3(sxz, sy, sxz);
                bounceY = Mathf.Sin(u * Mathf.Pi) * _cellRadius * 0.16f;
            }
            var dx = Mathf.Sin(t * c.DriftSpeed + c.Phase) * c.DriftSpan;
            var dz = Mathf.Cos(t * c.DriftSpeed * 0.65f + c.Phase) * (c.DriftSpan * 0.28f);
            var dy = Mathf.Sin(t * 0.85f + c.Phase * 1.7f) * c.BobAmp;
            c.Root.Position = _effectsRoot!.ToLocal(c.Origin + new Vector3(dx, dy + bounceY, dz));
            c.Root.Scale = bounceScale;
            c.WorldPosition = c.Root.GlobalPosition;
        }
    }

    private void AdvanceButterflies(float dt)
    {
        var t = (float)_clock;
        foreach (var bf in _butterflies)
        {
            if (!GodotObject.IsInstanceValid(bf.Root)) continue;
            var boostLift = 0f;
            var spdMul = 1.0f;
            if (bf.FlutterBoostTimer > 0f)
            {
                bf.FlutterBoostTimer = Math.Max(0f, bf.FlutterBoostTimer - dt);
                var u = 1f - bf.FlutterBoostTimer / 2.0f;
                boostLift = Mathf.Sin(u * Mathf.Pi) * _cellRadius * 0.55f;
                spdMul = 1f + 1.4f * Math.Min(1f, bf.FlutterBoostTimer / 0.8f);
            }
            bf.Phase += bf.Speed * spdMul * dt;
            // Figure-8 Lissajous garden path!
            var p = bf.Phase;
            var x = bf.Anchor.X + Mathf.Sin(p) * bf.RadiusX;
            var z = bf.Anchor.Z + Mathf.Sin(p * 2f) * bf.RadiusZ * 0.55f;
            var y = bf.Anchor.Y + bf.Altitude + Mathf.Sin(p * 3f) * _cellRadius * 0.10f + boostLift;
            var vx = Mathf.Cos(p) * bf.RadiusX;
            var vz = Mathf.Cos(p * 2f) * bf.RadiusZ * 1.1f;
            var yaw = Mathf.Atan2(vx, vz);

            bf.Root.Transform = new Transform3D(
                new Basis(Vector3.Up, yaw),
                _effectsRoot!.ToLocal(new Vector3(x, y, z)));
            bf.WorldPosition = bf.Root.GlobalPosition;

            var flap = Mathf.Sin(t * bf.FlapSpeed + p) * Mathf.DegToRad(52f);
            bf.LeftWing.Rotation = new Vector3(0f, 0f, flap);
            bf.RightWing.Rotation = new Vector3(0f, 0f, -flap);
        }
    }

    private void AdvanceCoastalWaveCrests(float dt)
    {
        var t = (float)_clock;
        foreach (var w in _waveCrests)
        {
            if (!GodotObject.IsInstanceValid(w.Node)) continue;
            // Smooth cyclical shore-lapping glide (0 -> 1 fade-in, glide, fade-out!)
            var u = (t * w.Speed + w.Phase) % 1.0f;
            if (u < 0f) u += 1.0f;
            var pos = w.BasePos + w.TravelDir * (u * w.TravelSpan);
            var env = Mathf.Sin(u * Mathf.Pi);
            w.Node.Position = _effectsRoot!.ToLocal(pos);
            w.Node.Scale = new Vector3(0.75f + 0.35f * env, Math.Max(0.05f, env), 0.75f + 0.35f * env);
        }
    }

    private void AdvancePopups(float dt)
    {
        for (var i = _popups.Count - 1; i >= 0; i--)
        {
            var pop = _popups[i];
            pop.Age += dt;
            if (pop.Age >= pop.Life || !GodotObject.IsInstanceValid(pop.Node))
            {
                if (GodotObject.IsInstanceValid(pop.Node)) pop.Node.QueueFree();
                _popups.RemoveAt(i);
                continue;
            }
            var u = pop.Age / pop.Life;
            switch (pop.Kind)
            {
                case PopupKind.FloatingProp:
                {
                    var s = u < 0.22f ? Mathf.Ease(u / 0.22f, 0.35f)
                        : u > 0.72f ? Mathf.Lerp(1f, 0.001f, (u - 0.72f) / 0.28f) : 1f;
                    pop.Node.Scale = Vector3.One * Math.Max(0.001f, s * pop.MaxScale);
                    pop.Node.Position = pop.Origin + Vector3.Up * (Mathf.Sin(u * Mathf.Pi * 0.85f) * pop.RiseHeight);
                    pop.Node.RotateY(dt * pop.SpinSpeed);
                    break;
                }
                case PopupKind.ExpandingRing:
                {
                    var s = Mathf.Lerp(0.18f, pop.MaxScale, Mathf.Ease(u, 0.45f));
                    var yThin = u > 0.65f ? Mathf.Lerp(1f, 0.001f, (u - 0.65f) / 0.35f) : 1f;
                    pop.Node.Scale = new Vector3(s, Math.Max(0.001f, yThin * s), s);
                    pop.Node.Position = pop.Origin + Vector3.Up * (u * pop.RiseHeight);
                    pop.Node.RotateY(dt * pop.SpinSpeed);
                    break;
                }
                case PopupKind.RainbowArch:
                {
                    var s = u < 0.25f ? Mathf.Ease(u / 0.25f, 0.3f)
                        : u > 0.75f ? Mathf.Lerp(1f, 0.001f, (u - 0.75f) / 0.25f) : 1f;
                    pop.Node.Scale = Vector3.One * Math.Max(0.001f, s * pop.MaxScale);
                    pop.Node.Position = pop.Origin + Vector3.Up * (Mathf.Sin(u * Mathf.Pi) * pop.RiseHeight);
                    break;
                }
                case PopupKind.WaterRipple:
                {
                    var s = Mathf.Lerp(0.15f, pop.MaxScale, Mathf.Ease(u, 0.55f));
                    var yThin = u > 0.60f ? Mathf.Lerp(1f, 0.001f, (u - 0.60f) / 0.40f) : 1f;
                    pop.Node.Scale = new Vector3(s, Math.Max(0.001f, yThin), s);
                    pop.Node.RotateY(dt * pop.SpinSpeed);
                    break;
                }
                case PopupKind.MeadowFlower:
                {
                    float s;
                    if (u < 0.14f)
                    {
                        var k = u / 0.14f;
                        s = Mathf.Sin(k * Mathf.Pi * 0.65f) * 1.12f; // playful pop-up overshoot!
                    }
                    else if (u < 0.82f)
                    {
                        s = 1.0f;
                    }
                    else
                    {
                        s = Mathf.Lerp(1.0f, 0.001f, (u - 0.82f) / 0.18f);
                    }
                    pop.Node.Scale = Vector3.One * Math.Max(0.001f, s * pop.MaxScale);
                    pop.Node.Rotation = new Vector3(0f, pop.Age * 0.25f, Mathf.Sin(pop.Age * 3.2f) * Mathf.DegToRad(5f));
                    break;
                }
            }
        }
    }

    private static (Vector3 Pos, Vector3 Dir, float Pitch, float Bank) SampleLoopKinematics(
        Vector3[] pts, float[] cum, float total, float dist)
    {
        var (pos, dir) = SampleLoop(pts, cum, total, dist);
        var eps = Math.Min(0.18f, total * 0.005f);
        var (pBack, dBack) = SampleLoop(pts, cum, total, dist - eps);
        var (pFwd, dFwd) = SampleLoop(pts, cum, total, dist + eps);
        var slope = (pFwd.Y - pBack.Y) / Math.Max(1e-4f, 2f * eps);
        var pitch = Mathf.Clamp(-Mathf.Atan(slope), -Mathf.DegToRad(10f), Mathf.DegToRad(10f));
        var crossY = dBack.X * dFwd.Z - dBack.Z * dFwd.X;
        var bank = Mathf.Clamp(crossY * 0.42f, -Mathf.DegToRad(6.5f), Mathf.DegToRad(6.5f));
        return (pos, dir, pitch, bank);
    }

    private static (Vector3 Pos, Vector3 Dir) SampleLoop(Vector3[] pts, float[] cum, float total, float dist)
    {
        dist %= total;
        if (dist < 0f) dist += total;
        var idx = Array.BinarySearch(cum, dist);
        if (idx < 0) idx = Math.Max(0, (~idx) - 1);
        idx = Math.Clamp(idx, 0, pts.Length - 2);
        var segLen = Math.Max(1e-5f, cum[idx + 1] - cum[idx]);
        var t = Mathf.Clamp((dist - cum[idx]) / segLen, 0f, 1f);
        var pos = pts[idx].Lerp(pts[idx + 1], t);
        var dir = pts[idx + 1] - pts[idx];
        dir.Y = 0f;
        dir = dir.LengthSquared() > 1e-6f ? dir.Normalized() : Vector3.Forward;
        return (pos, dir);
    }

    private void AdvanceBounces(float dt)
    {
        if (_bounces.Count == 0) return;
        List<ulong>? finished = null;
        foreach (var (id, b) in _bounces)
        {
            if (!GodotObject.IsInstanceValid(b.Target))
            {
                (finished ??= []).Add(id);
                continue;
            }
            b.Elapsed += dt;
            var u = b.Elapsed / b.Duration;
            if (u >= 1f)
            {
                b.Target.Transform = b.Rest;
                (finished ??= []).Add(id);
                continue;
            }
            var decay = Mathf.Exp(-3.8f * u);
            var osc = Mathf.Sin(u * Mathf.Tau * 1.65f) * decay * b.Strength;
            if (b.IsBalloon)
            {
                var lift = Mathf.Sin(u * Mathf.Pi) * _cellRadius * 0.45f * b.Strength;
                var sway = Mathf.Sin(u * Mathf.Tau * 2.0f) * decay * Mathf.DegToRad(11f);
                var sy = 1f + osc * 0.14f;
                var sxz = 1f - osc * 0.08f;
                b.Target.Transform = new Transform3D(
                    b.Rest.Basis * new Basis(Vector3.Forward, sway) * Basis.FromScale(new Vector3(sxz, sy, sxz)),
                    b.Rest.Origin + Vector3.Up * lift);
            }
            else
            {
                var sy = 1f - Mathf.Sin(u * Mathf.Tau * 1.45f) * decay * 0.22f * b.Strength;
                var sxz = 1f / Mathf.Sqrt(Math.Max(0.68f, sy));
                var hop = Math.Max(0f, -Mathf.Cos(u * Mathf.Tau) * 0.5f + 0.5f) * decay * _cellRadius * 0.08f * b.Strength;
                b.Target.Transform = new Transform3D(
                    b.Rest.Basis * Basis.FromScale(new Vector3(sxz, sy, sxz)),
                    b.Rest.Origin + Vector3.Up * hop);
            }
        }
        if (finished != null)
            foreach (var id in finished) _bounces.Remove(id);
    }

    private void AdvanceParticles(float dt)
    {
        for (var i = _particles.Count - 1; i >= 0; i--)
        {
            var p = _particles[i];
            p.Age += dt;
            if (p.Age >= p.Life || !GodotObject.IsInstanceValid(p.Node))
            {
                if (GodotObject.IsInstanceValid(p.Node)) p.Node.QueueFree();
                _particles.RemoveAt(i);
                continue;
            }
            p.Velocity.Y += p.Gravity * dt;
            p.Velocity *= MathF.Max(0.1f, 1f - p.Drag * dt);
            var nextPos = p.Node.Position + p.Velocity * dt;
            if (p.BounceFloor && nextPos.Y < p.FloorY)
            {
                nextPos.Y = p.FloorY;
                p.Velocity.Y = MathF.Abs(p.Velocity.Y) * 0.48f;
                p.Velocity.X *= 0.72f;
                p.Velocity.Z *= 0.72f;
            }
            p.Node.Position = nextPos;
            p.Node.Rotation += p.Spin * dt;
            var u = p.Age / p.Life;
            var s = u < 0.65f
                ? Mathf.Lerp(p.StartScale, p.EndScale, u / 0.65f)
                : Mathf.Lerp(p.EndScale, 0.001f, (u - 0.65f) / 0.35f);
            p.Node.Scale = Vector3.One * Math.Max(0.001f, s);
        }
    }

    private void SpawnSingleSteamPuff(Vector3 worldPos, bool big, bool rainbow)
    {
        if (_particles.Count > 150 || !GodotObject.IsInstanceValid(_effectsRoot)) return;
        var rainbowCols = new[] { "f68c8c", "f6c468", "f6e678", "84dc98", "84ccf6", "c69cf6" };
        var hex = rainbow ? rainbowCols[_rng.RandiRange(0, rainbowCols.Length - 1)] : (big ? "fffaf0" : "f7f2e6");
        var node = new MeshInstance3D
        {
            Mesh = _cloudMesh,
            MaterialOverride = PaperMat(hex),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Position = _effectsRoot!.ToLocal(worldPos)
        };
        _effectsRoot.AddChild(node);
        var r = _cellRadius;
        _particles.Add(new OrigamiParticle
        {
            Node = node,
            Velocity = new Vector3(_rng.RandfRange(-0.08f, 0.08f) * r, _rng.RandfRange(0.32f, 0.48f) * r, _rng.RandfRange(-0.08f, 0.08f) * r),
            Spin = new Vector3(_rng.RandfRange(-1.5f, 1.5f), _rng.RandfRange(-1.5f, 1.5f), _rng.RandfRange(-1.5f, 1.5f)),
            Gravity = 0.05f * r,
            Drag = 0.8f,
            Life = big ? 1.15f : 0.85f,
            StartScale = r * (big ? 0.048f : 0.032f),
            EndScale = r * (big ? 0.120f : 0.075f)
        });
    }

    private void SpawnThemedBurst(Vector3 worldPos, BurstTheme theme, int count)
    {
        if (!GodotObject.IsInstanceValid(_effectsRoot)) return;
        var r = _cellRadius;
        var localOrigin = _effectsRoot!.ToLocal(worldPos);
        var palette = theme switch
        {
            BurstTheme.Confetti => new[] { "f37a9c", "f6cf58", "72c8e8", "8cd696", "c68ce8" },
            BurstTheme.CrystalMagic => new[] { "8ad8f8", "c8a4f4", "fce072", "eaf6ff" },
            BurstTheme.RainbowCloud => new[] { "f47878", "f6b656", "f6e466", "78d688", "78c4f4", "ba8cf4", "faf7f0" },
            BurstTheme.VolcanoSmoke => new[] { "625d66", "857d84", "e87c38", "f4b844" },
            BurstTheme.StationSteam => new[] { "fcf8f0", "f2eadc", "f4cf5c" },
            BurstTheme.BalloonStars => new[] { "f6d458", "f498b8", "8ad4f4", "fff6d8" },
            BurstTheme.WaterSplash => new[] { "f4fcff", "c8eef8", "8ed8ee" },
            BurstTheme.GoldCoins => new[] { "f6d458", "ebb63a", "fff2b8" },
            _ => new[] { "84bf6c", "a6d67c", "f4dc74", "f4b4cc" }
        };

        for (var i = 0; i < count; i++)
        {
            if (_particles.Count > 170) break;
            var hex = palette[i % palette.Length];
            var isPuff = theme is BurstTheme.StationSteam or BurstTheme.VolcanoSmoke && (i % 3 != 2)
                || (theme == BurstTheme.RainbowCloud && i % 3 == 0);
            var mesh = isPuff
                ? _cloudMesh
                : theme is BurstTheme.CrystalMagic or BurstTheme.BalloonStars
                    ? _starMesh
                    : theme == BurstTheme.WaterSplash ? _cloudMesh : _diamondMesh;
            var node = new MeshInstance3D
            {
                Mesh = mesh,
                MaterialOverride = PaperMat(hex),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = localOrigin + new Vector3(_rng.RandfRange(-0.08f, 0.08f) * r, _rng.RandfRange(0f, 0.06f) * r, _rng.RandfRange(-0.08f, 0.08f) * r)
            };
            _effectsRoot.AddChild(node);

            var angle = (i / (float)count) * Mathf.Tau + _rng.RandfRange(-0.25f, 0.25f);
            var horiz = _rng.RandfRange(0.45f, 0.98f) * r;
            var up = isPuff ? _rng.RandfRange(0.55f, 0.95f) * r : _rng.RandfRange(0.88f, 1.50f) * r;
            _particles.Add(new OrigamiParticle
            {
                Node = node,
                Velocity = new Vector3(Mathf.Cos(angle) * horiz, up, Mathf.Sin(angle) * horiz),
                Spin = new Vector3(_rng.RandfRange(-6f, 6f), _rng.RandfRange(-6f, 6f), _rng.RandfRange(-6f, 6f)),
                Gravity = isPuff ? 0.12f * r : -1.95f * r,
                Drag = isPuff ? 1.1f : 0.65f,
                Life = _rng.RandfRange(0.75f, 1.25f),
                StartScale = r * (isPuff ? 0.045f : (theme == BurstTheme.WaterSplash ? 0.036f : 0.056f)),
                EndScale = r * (isPuff ? 0.115f : (theme == BurstTheme.WaterSplash ? 0.044f : 0.072f))
            });
        }
    }

    private static BurstTheme ResolveTheme(string code, string name, IReadOnlyList<string>? tags)
    {
        var n = name ?? "";
        if (tags != null && tags.Any(t => string.Equals(t, "STATION", StringComparison.OrdinalIgnoreCase))
            && (n.Contains("火车站") || code is "D1" or "H4" or "I1"))
            return BurstTheme.StationSteam;
        if (n.Contains("水晶") || n.Contains("运动场") || n.Contains("暮光") || n.Contains("韵律") || n.Contains("谐律") || n.Contains("皇城") || n.Contains("中心城"))
            return BurstTheme.CrystalMagic;
        if (n.Contains("天气") || n.Contains("云中") || n.Contains("彩虹") || n.Contains("云宝") || n.Contains("骏鹰"))
            return BurstTheme.RainbowCloud;
        if (n.Contains("巨龙") || n.Contains("地狱") || n.Contains("狮鹫") || n.Contains("旧城堡"))
            return BurstTheme.VolcanoSmoke;
        if (n.Contains("集市") || n.Contains("高档") || n.Contains("维加斯") || n.Contains("商业"))
            return BurstTheme.GoldCoins;
        if (n.Contains("方糖") || n.Contains("友谊") || n.Contains("时装") || n.Contains("苹果") || n.Contains("市政厅") || n.Contains("宴会"))
            return BurstTheme.Confetti;
        return BurstTheme.NatureLeaves;
    }

    private void BuildSharedParticleMeshes()
    {
        _diamondMesh = new PrismMesh { Size = new Vector3(1.0f, 1.2f, 0.22f) };
        _cloudMesh = new SphereMesh { Radius = 0.55f, Height = 0.95f, RadialSegments = 6, Rings = 3 };
        _starMesh = new SphereMesh { Radius = 0.52f, Height = 1.25f, RadialSegments = 4, Rings = 2 };
        _coinMesh = new CylinderMesh { TopRadius = 0.60f, BottomRadius = 0.60f, Height = 0.20f, RadialSegments = 8 };
    }

    private StandardMaterial3D PaperMat(string hex)
    {
        if (_materials.TryGetValue(hex, out var mat)) return mat;
        mat = new StandardMaterial3D
        {
            AlbedoColor = new Color(hex),
            Roughness = 0.88f,
            Metallic = 0.0f,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.PerPixel
        };
        _materials[hex] = mat;
        return mat;
    }

    private static bool RayHitsSphere(Vector3 ro, Vector3 rd, Vector3 center, float radius, out float hitT)
    {
        hitT = float.MaxValue;
        var oc = ro - center;
        var b = oc.Dot(rd);
        var c = oc.Dot(oc) - radius * radius;
        var disc = b * b - c;
        if (disc < 0f) return false;
        var t = -b - Mathf.Sqrt(disc);
        if (t < 0f) t = -b + Mathf.Sqrt(disc);
        if (t < 0f) return false;
        hitT = t;
        return true;
    }
}
