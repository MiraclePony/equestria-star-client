using System;
using System.Collections.Generic;
using Godot;

namespace EquestriaStar.UI;

/// <summary>
/// 选角立体书桌面场景、热气球过场与棋盘棋子共用的折纸/木雕 3D 套件：
/// - 3D 平放精装立体书（雾紫布面 + 金护角 + 拱形展开书页 + 灰玫书签带）与暖阳木桌、远景折纸丘陵云天背景
/// - 复用游戏内折纸热气球资产 BG101（part01~12.glb）
/// - 加载 10 位可控角色的手工木雕小马 3D 棋子模型（res://assets/art/characters/pieces/*.glb）
/// - 完整 10 位角色真实卡面数值、特权技能与角色简介（供鼠标悬停清晰检视）
/// - 折纸白云、暖阳蓝天球与单峰钟形平滑曲线
/// </summary>
public static class PapercraftBalloonKit
{
    public const string CardBackAssetPath = "res://assets/characters/cards/角色卡背.jpg";
    public const string C4StudyStageGlbPath = "res://assets/art/ui/select_stage/c4_study_stage.glb";
    public const string CardStandeeFrameGlbPath = "res://assets/art/ui/select_stage/card_standee_frame.glb";
    private const string BalloonDir = "res://assets/art/models/environment/BG101/";
    private const string PieceDir = "res://assets/art/characters/pieces/";
    private const int BalloonPartCount = 12;

    /// <summary>纯 3D C4 小马主题书房平放立体书舞台的统一相机机位（选角页与起飞过场第 0 帧逐像素共用；略微抬高阅读俯角以清晰展现书页凹槽轨道与贴书折纸底座）。</summary>
    public static readonly Vector3 DioramaCameraPos = new(0f, 3.42f, 8.55f);
    public static readonly Vector3 DioramaCameraTarget = new(0f, 0.96f, -0.52f);
    public const float DioramaCameraFov = 35f;

    /// <summary>精确匹配 c4_study_stage.glb 中平放精装书页顶面的世界 Y 坐标，确保折纸立牌底座与中央热气球严丝合缝贴合书面。</summary>
    public static float EvaluateStudyBookSurfaceY(float x)
    {
        const float pageHalfW = 4.35f;
        var u = Math.Clamp(MathF.Abs(x) / pageHalfW, 0f, 1f);
        var arch = MathF.Sin(u * Mathf.Pi * 0.86f) * 0.085f;
        var spineDip = (1f - MathF.Exp(-u * 6.0f)) * 0.050f;
        return -0.23f + 0.09f + 0.065f + arch + spineDip;
    }

    /// <summary>书页曲面在 x 处的局部斜率 dY/dX，用于让立牌折纸底座自然贴合左右书页弧度。</summary>
    public static float EvaluateStudyBookSlopeX(float x)
    {
        const float eps = 0.04f;
        return (EvaluateStudyBookSurfaceY(x + eps) - EvaluateStudyBookSurfaceY(x - eps)) / (2f * eps);
    }

    public readonly record struct CharacterLore(
        string Name,
        string Identity,
        string SkillTitle,
        string SkillDesc,
        string Bio,
        int Strength,
        int Speed,
        int Social,
        int Magic,
        int Mind,
        int Charm,
        bool HasStats = true);

    private static readonly IReadOnlyDictionary<string, CharacterLore> LoreByCode =
        new Dictionary<string, CharacterLore>(StringComparer.OrdinalIgnoreCase)
        {
            ["INITIAL_CHANCE_DICE"] = new("机遇骰子", "吉祥物 · 陆马", "特权", "使判定结果点数 +3（一局两次）", "“他们说这个游戏差一个人，我就来了”", 2, 2, 3, 2, 2, 3),
            ["INITIAL_BIG_BRIAN"] = new("大布莱恩", "？？？ · 陆马", "变形魔法", "每回合开始前，选择自己角色的一个面板使其 +1，持续一回合", "没马知道他的名字、来自哪，更没马知道他是来干什么的", 2, 2, 1, 2, 3, 1),
            ["INITIAL_ORANGE_FEATHER"] = new("橙羽", "实习生 · 飞马", "实习任务", "你可在任意地点领取一个任务（一局一次）", "刚入社会，清澈而愚蠢", 2, 3, 2, 2, 3, 2),
            ["INITIAL_XUN_YU"] = new("循雨", "（前）天气工厂员工 · 飞马", "讨薪成功", "当你首次到达天气工厂时，获得 4 金币", "“中心城昨日的暴雨系外包人员失误所为，现已开除”", 3, 3, 2, 2, 2, 2),
            ["INITIAL_HONG_FANG"] = new("红方", "赌徒 · 陆马", "神之一手", "把骰子点数变为 6（一局一次）", "不是每个赌徒都有独门秘诀，要不他怎么会沦落至此", 3, 2, 2, 2, 3, 2),
            ["INITIAL_EGG_WHITE"] = new("蛋黄", "旅行者 · 独角兽", "启动资金", "你前两次使用铁路时免费", "为追随美食与美景而出发", 2, 2, 3, 2, 2, 3),
            ["INITIAL_TURBID_STAR"] = new("浊星", "落榜生 · 独角兽", "魔法把戏", "将一个道具的种类改变为任意种类（一局一次）", "离皇家魔法学院普招线差个一百多分吧", 3, 2, 2, 3, 2, 2),
            ["INITIAL_EQUATIONS"] = new("正负等式", "穿越者 · 陆马", "吴先生的馈赠", "开局抽取三张随机道具，选择获得其中一个，将其余的洗回道具牌堆", "我重生了，这一世我变成了一只马", 4, 2, 2, 2, 2, 2),
            ["INITIAL_YE_LING"] = new("夜灵", "夜骐 · 蝙蝠小马", "通宵", "获得一个额外回合（一局一次）", "到中心城求学，但是作为被歧视已久的夜骐，诸事不顺", 2, 3, 2, 3, 2, 2),
            ["INITIAL_DAN_QING"] = new("丹青", "东方小马 · 弯角", "（被）种族歧视", "你需获得 22 声望才获胜", "夜灵的朋友，作为弯角的东方小马，在被歧视这一块与夜灵很有共同语言", 1, 2, 4, 2, 2, 3),
            ["RANDOM"] = new("随机角色", "未知旅伴", "命运之选", "倒计时结束后由服务端从剩余可用角色中随机分配一位伴你启程", "把这场小马国之旅交给未知的惊喜", 0, 0, 0, 0, 0, 0, HasStats: false)
        };

    private static readonly IReadOnlyDictionary<string, string> PieceSlugByCode =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["INITIAL_CHANCE_DICE"] = "dice",
            ["INITIAL_BIG_BRIAN"] = "big_brian",
            ["INITIAL_ORANGE_FEATHER"] = "orange_feather",
            ["INITIAL_XUN_YU"] = "xun_yu",
            ["INITIAL_HONG_FANG"] = "hong_fang",
            ["INITIAL_EGG_WHITE"] = "egg_yolk",
            ["INITIAL_TURBID_STAR"] = "turbid_star",
            ["INITIAL_EQUATIONS"] = "equations",
            ["INITIAL_YE_LING"] = "ye_ling",
            ["INITIAL_DAN_QING"] = "dan_qing"
        };

    private static Shader? _cardFaceShader;
    private static Shader? _skyDomeShader;
    private static Shader? _warmWoodShader;
    private static Texture2D? _cardBackTexture;

    public readonly record struct BalloonMetrics(
        float Height,
        float Width,
        float BasketRimY,
        float BasketRadius,
        float EnvelopeCenterY,
        float EnvelopeRadius);

    public static CharacterLore GetCharacterLore(string? code, string fallbackName = "")
    {
        if (!string.IsNullOrWhiteSpace(code) && LoreByCode.TryGetValue(code.Trim(), out var lore))
        {
            return lore;
        }

        return new CharacterLore(
            string.IsNullOrWhiteSpace(fallbackName) ? "未知角色" : fallbackName,
            "旅伴",
            "角色特权",
            "请查看牌面技能说明",
            "准备登上热气球前往小马国。",
            2, 2, 2, 2, 2, 2, HasStats: false);
    }

    /// <summary>单峰钟形 SmootherStep（首尾一阶、二阶导数均为 0，消除折角生硬感）。</summary>
    public static float SmootherStep(float u)
    {
        u = Math.Clamp(u, 0f, 1f);
        return u * u * u * (u * (u * 6f - 15f) + 10f);
    }

    public static float EaseOutCubic(float u)
    {
        u = Math.Clamp(u, 0f, 1f);
        var inv = 1f - u;
        return 1f - inv * inv * inv;
    }

    public static float EaseOutBack(float u, float overshoot = 1.35f)
    {
        u = Math.Clamp(u, 0f, 1f);
        var t = u - 1f;
        return 1f + (overshoot + 1f) * t * t * t + overshoot * t * t;
    }

    /// <summary>
    /// 实例化纯 3D 建模还原的 C4 小马主题书房与窗外小马国全景（c4_study_stage.glb），
    /// 并装配暖阳蓝天球与右侧纸灯笼暖光源；零 AI 图片，全实机 3D 几何与真实光影。
    /// </summary>
    public static Node3D BuildC4StudyStage3D(Vector3 sunDirection, out MeshInstance3D skyDome)
    {
        var root = new Node3D { Name = "C4StudyStage3D" };
        skyDome = BuildSkyDome(sunDirection, 480f);
        root.AddChild(skyDome);

        if (ResourceLoader.Exists(C4StudyStageGlbPath) && GD.Load<PackedScene>(C4StudyStageGlbPath) is { } packed)
        {
            var stage = packed.Instantiate<Node3D>();
            stage.Name = "C4StudyModel";
            root.AddChild(stage);
            PolishStudyStageMaterials(stage);
        }
        else
        {
            // 极端降级保护：回退到程序化平放立体书场景
            var fallback = BuildTabletopBookBackdrop(sunDirection, out var fbSky, out _);
            fbSky.QueueFree();
            root.AddChild(fallback);
        }

        // 右侧马蹄铁镂空纸灯笼的温暖局部烛光（柔和照亮右侧精装书、卷轴与书页右缘）
        var lanternLight = new OmniLight3D
        {
            Name = "LanternWarmLight",
            Position = new Vector3(4.55f, 0.38f, -3.28f),
            LightColor = new Color("ffd17c"),
            LightEnergy = 1.45f,
            OmniRange = 3.4f,
            OmniAttenuation = 1.7f,
            ShadowEnabled = false
        };
        root.AddChild(lanternLight);

        return root;
    }

    /// <summary>创建真实物理远景景深虚化配置（前景立体书、卡环与热气球锐利清晰，窗外 3D 小马国呈现柔美焦外虚化）。</summary>
    public static CameraAttributesPractical BuildStudyDofAttributes(float blurAmount = 0.14f)
    {
        return new CameraAttributesPractical
        {
            DofBlurFarEnabled = blurAmount > 0.001f,
            DofBlurFarDistance = 14.5f,
            DofBlurFarTransition = 8.5f,
            DofBlurAmount = blurAmount
        };
    }

    private static void PolishStudyStageMaterials(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is MeshInstance3D mi && mi.Mesh != null)
            {
                // 窗外远景物体不投射无谓阴影，保持柔和空气感；窗帘双面可见
                var n = mi.Name.ToString();
                var isOutside = n.StartsWith("Eq", StringComparison.Ordinal)
                    || n.StartsWith("Cant", StringComparison.Ordinal)
                    || n.StartsWith("Canterlot", StringComparison.Ordinal)
                    || n.StartsWith("Rainbow", StringComparison.Ordinal)
                    || n.StartsWith("Waterfall", StringComparison.Ordinal)
                    || n.StartsWith("Dist", StringComparison.Ordinal);
                if (isOutside || n.StartsWith("SheerCurtain", StringComparison.Ordinal))
                {
                    mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                }

                for (var s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
                {
                    if (mi.GetActiveMaterial(s) is StandardMaterial3D std)
                    {
                        var dup = (StandardMaterial3D)std.Duplicate();
                        if (n.StartsWith("SheerCurtain", StringComparison.Ordinal))
                        {
                            // 单层不透明柔光窗帘 + 双面可见：彻底杜绝 Forward+ 半透明褶皱自排序闪烁！
                            dup.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
                            dup.Transparency = BaseMaterial3D.TransparencyEnum.Disabled;
                        }
                        if (n.StartsWith("ArchedPagesTop", StringComparison.Ordinal) || n.StartsWith("WalnutDesk", StringComparison.Ordinal))
                        {
                            dup.Roughness = MathF.Max(dup.Roughness, 0.88f);
                        }
                        mi.SetSurfaceOverrideMaterial(s, dup);
                    }
                }
            }

            PolishStudyStageMaterials(child);
        }
    }

    public static Texture2D? LoadCardBack()
    {
        if (_cardBackTexture != null && GodotObject.IsInstanceValid(_cardBackTexture))
        {
            return _cardBackTexture;
        }

        _cardBackTexture = ResourceLoader.Exists(CardBackAssetPath)
            ? GD.Load<Texture2D>(CardBackAssetPath)
            : null;
        return _cardBackTexture;
    }

    // ───────────────────────────── 3D 平放立体书 + 暖阳桌面 + 远景折纸丘陵云天 ─────────────────────────────

    /// <summary>
    /// 构建选角与起飞共用的“平放立体书桌面舞台”：
    /// - 暖蜂蜜木色书桌（带轻微纸绒木纹与斜角桌沿，承接书本/角色卡/热气球的真实柔和投影）
    /// - 平放在桌上的 3D 精装摊开立体书（雾紫布面、4 个低调金护角、两侧自然拱起的奶油色厚书页、中央书脊阴影、灰玫燕尾书签、书页边缘折纸小丘剪影）
    /// - 书桌后方开阔的阳光粉彩远景：多层柔和鼠尾草/淡雾蓝折纸远山、几棵小折纸松树与漂浮折纸白云，无缝衔接到上方暖阳蓝天！
    /// </summary>
    public static Node3D BuildTabletopBookBackdrop(Vector3 sunDirection, out MeshInstance3D skyDome, out List<(Node3D Cloud, Vector3 Home, float Phase)> ambientClouds)
    {
        var root = new Node3D { Name = "TabletopBookDiorama" };
        ambientClouds = [];

        // 1) 柔和暖阳蓝天球（与预热宣传片、P9 阳光折纸一脉相承）
        skyDome = BuildSkyDome(sunDirection, 420f);
        root.AddChild(skyDome);

        // 2) 暖蜂蜜木桌面（使用干净的程序化浅木纹材质，绝不误用 normal map 当贴图；承接书本/卡环/热气球真实投影）
        var deskMat = new ShaderMaterial { Shader = GetWarmWoodShader() };
        var deskTrimMat = MakePaperMaterial(new Color("8c6142"), roughness: 0.90f);

        var deskTop = new MeshInstance3D
        {
            Name = "WoodenDeskTop",
            Mesh = new BoxMesh { Size = new Vector3(26f, 0.36f, 11.8f) },
            MaterialOverride = deskMat,
            Position = new Vector3(0f, -0.34f, 0.95f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        root.AddChild(deskTop);

        // 桌沿浅暖装饰条，增加空间进深
        var deskBackEdge = new MeshInstance3D
        {
            Name = "DeskBackRail",
            Mesh = new BoxMesh { Size = new Vector3(26f, 0.14f, 0.28f) },
            MaterialOverride = deskTrimMat,
            Position = new Vector3(0f, -0.16f, -4.92f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        root.AddChild(deskBackEdge);

        // 3) 平放在木桌中央的 3D 精装立体书（Y=0 为书页展开基准面）
        var book = BuildFlatOpenBook();
        book.Position = new Vector3(0f, -0.155f, 0.25f);
        root.AddChild(book);

        // 4) 书桌远方的粉彩阳光折纸丘陵与小树（克制低饱和但层次分明，为热气球起飞留出开阔蓝天）
        var scenery = new Node3D { Name = "DistantPapercraftHorizon" };
        root.AddChild(scenery);

        var rng = new RandomNumberGenerator { Seed = 20261130 };
        var hillDefs = new (Vector3 Pos, Vector3 Scale, string ColorHex)[]
        {
            // 中景柔和草绿折纸山坡（低矮舒缓，留出大片阳光蓝天与白云空间！）
            (new(-13.8f, -3.4f, -15.5f), new(8.8f, 3.4f, 4.5f), "9db68a"),
            (new(-4.5f,  -3.6f, -17.2f), new(9.8f, 3.0f, 4.5f), "abc297"),
            (new(5.6f,   -3.5f, -16.6f), new(9.2f, 3.2f, 4.5f), "98b287"),
            (new(14.5f,  -3.3f, -15.0f), new(8.6f, 3.5f, 4.5f), "8fa97e"),
            // 远景低饱和雾青远山（错落柔和地平线，不挡上方蓝天与云朵）
            (new(-18.5f, -4.1f, -29.0f), new(14.0f, 5.4f, 6.0f), "a5bbc9"),
            (new(-5.8f,  -4.5f, -32.0f), new(15.0f, 4.9f, 6.0f), "b3c6d3"),
            (new(8.2f,   -4.3f, -30.5f), new(14.5f, 5.2f, 6.0f), "a2b8c7"),
            (new(20.5f,  -3.9f, -28.0f), new(13.5f, 5.6f, 6.0f), "9cb3c3"),
        };

        foreach (var (pos, sc, hex) in hillDefs)
        {
            var h = new MeshInstance3D
            {
                Mesh = Facet(new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 12, Rings = 5 }, sc),
                MaterialOverride = MakePaperMaterial(new Color(hex), roughness: 0.95f, emission: 0.03f),
                Position = pos,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            scenery.AddChild(h);
        }

        // 远坡上点缀少量克制的小折纸松树
        var treeGreen = MakePaperMaterial(new Color("78946c"), roughness: 0.94f, emission: 0.02f);
        var treeGreen2 = MakePaperMaterial(new Color("68845e"), roughness: 0.94f, emission: 0.02f);
        var trunkMat = MakePaperMaterial(new Color("8f6d52"), roughness: 0.94f);
        var treeSpots = new Vector3[]
        {
            new(-11.4f, -0.55f, -13.2f), new(-9.8f, -0.70f, -13.9f), new(-8.1f, -0.82f, -14.5f),
            new(8.6f, -0.78f, -14.0f), new(10.3f, -0.62f, -13.4f), new(12.2f, -0.48f, -13.0f),
            new(-14.6f, -0.35f, -12.6f), new(14.0f, -0.40f, -12.5f)
        };
        for (var i = 0; i < treeSpots.Length; i++)
        {
            var tp = treeSpots[i];
            var tree = new Node3D { Position = tp, Scale = Vector3.One * rng.RandfRange(0.78f, 1.18f) };
            tree.AddChild(new MeshInstance3D
            {
                Mesh = Facet(new CylinderMesh { TopRadius = 0.07f, BottomRadius = 0.09f, Height = 0.42f, RadialSegments = 6 }, Vector3.One),
                MaterialOverride = trunkMat,
                Position = new Vector3(0f, 0.21f, 0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            tree.AddChild(new MeshInstance3D
            {
                Mesh = Facet(new CylinderMesh { TopRadius = 0.02f, BottomRadius = 0.44f, Height = 1.10f, RadialSegments = 6 }, Vector3.One),
                MaterialOverride = i % 2 == 0 ? treeGreen : treeGreen2,
                Position = new Vector3(0f, 0.88f, 0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            scenery.AddChild(tree);
        }

        // 远空漂浮的暖白折纸白云（高度精准落在选角蓝天视野中，让画面明亮生动且与起飞云海自然一体！）
        var white = new Color("fffaf0");
        var shade = new Color("eaf0f8");
        var cloudDefs = new (Vector3 Pos, float Size)[]
        {
            (new(-10.8f, 4.1f, -20f), 1.55f),
            (new(-4.6f,  5.0f, -24f), 1.75f),
            (new(4.9f,   4.7f, -23f), 1.65f),
            (new(11.4f,  3.8f, -19f), 1.50f),
            (new(-16.0f, 2.8f, -25f), 1.95f),
            (new(16.2f,  2.9f, -24f), 1.90f),
            (new(0.4f,   6.4f, -28f), 2.05f),
        };
        foreach (var (pos, size) in cloudDefs)
        {
            var c = BuildPaperCloud(rng, size, rng.Randf() < 0.5f ? white : shade, white);
            c.Position = pos;
            c.RotationDegrees = new Vector3(0f, rng.RandfRange(-25f, 25f), 0f);
            scenery.AddChild(c);
            ambientClouds.Add((c, pos, rng.Randf() * Mathf.Tau));
        }

        return root;
    }

    private static float EvaluateBookPageY(float x, float halfW, float thickness)
    {
        var u = Math.Clamp(MathF.Abs(x) / MathF.Max(0.01f, halfW), 0f, 1f);
        // 书脊处向下自然收谷，中段柔和拱起，外沿平稳回落
        var arch = MathF.Sin(u * Mathf.Pi * 0.86f) * 0.16f;
        var spineDip = (1f - MathF.Exp(-u * 6.5f)) * 0.10f;
        return thickness * 0.30f + arch + spineDip;
    }

    /// <summary>构建平放的 3D 精装摊开立体书（雾紫布封、金护角、闭合拱形奶油书页、贴面罗盘压纹、燕尾丝带与书页立体折纸装饰）。</summary>
    public static Node3D BuildFlatOpenBook()
    {
        var book = new Node3D { Name = "FlatOpenStorybook" };

        const float halfW = 4.35f;
        const float depth = 5.65f;
        const float pageHalfW = halfW - 0.10f;
        const float pageDepth = depth - 0.16f;
        const float pageThickness = 0.22f;

        var coverMat = MakePaperMaterial(new Color("8f7b9b"), roughness: 0.90f);
        var spineMat = MakePaperMaterial(new Color("756280"), roughness: 0.92f);
        var goldMat = MakePaperMaterial(new Color("cca04b"), roughness: 0.46f, metallic: 0.22f);
        var pageEdgeMat = MakePaperMaterial(new Color("ded0b8"), roughness: 0.95f);
        var pageTopMat = MakePaperMaterial(new Color("f4ebdb"), roughness: 0.94f);
        var roseMat = MakePaperMaterial(new Color("cfa79e"), roughness: 0.88f);
        var inkLineMat = MakePaperMaterial(new Color("c4ad8c"), roughness: 0.92f);

        // 封皮左右硬板 + 中央书脊
        foreach (var sign in new[] { -1f, 1f })
        {
            book.AddChild(new MeshInstance3D
            {
                Name = sign < 0 ? "CoverLeft" : "CoverRight",
                Mesh = new BoxMesh { Size = new Vector3(halfW + 0.22f, 0.10f, depth + 0.34f) },
                MaterialOverride = coverMat,
                Position = new Vector3(sign * (halfW * 0.5f + 0.14f), 0.05f, 0f)
            });
        }

        book.AddChild(new MeshInstance3D
        {
            Name = "BookSpine",
            Mesh = new BoxMesh { Size = new Vector3(0.42f, 0.09f, depth + 0.38f) },
            MaterialOverride = spineMat,
            Position = new Vector3(0f, 0.045f, 0f)
        });

        // 四角低调金护角
        foreach (var sx in new[] { -1f, 1f })
        {
            foreach (var sz in new[] { -1f, 1f })
            {
                book.AddChild(new MeshInstance3D
                {
                    Name = "GoldCorner",
                    Mesh = new BoxMesh { Size = new Vector3(0.46f, 0.125f, 0.46f) },
                    MaterialOverride = goldMat,
                    Position = new Vector3(sx * (halfW + 0.06f), 0.0625f, sz * (depth * 0.5f - 0.04f))
                });
            }
        }

        // 左右闭合拱形厚书页（顶面奶油纸页 + 精确贴合曲面的前后左右叠页侧壁，绝无穿插与 Z-fighting！）
        book.AddChild(new MeshInstance3D
        {
            Name = "ArchedPagesTop",
            Mesh = BuildArchedPagesTopMesh(pageHalfW, pageDepth, pageThickness),
            MaterialOverride = pageTopMat,
            Position = new Vector3(0f, 0.10f, 0f)
        });

        book.AddChild(new MeshInstance3D
        {
            Name = "ArchedPagesSkirts",
            Mesh = BuildArchedPagesSkirtMesh(pageHalfW, pageDepth, pageThickness),
            MaterialOverride = pageEdgeMat,
            Position = new Vector3(0f, 0.10f, 0f)
        });

        // 书页表面精确贴合曲面的金色圆环与中央书脊微阴影带（承托热气球与立起的角色卡环）
        book.AddChild(new MeshInstance3D
        {
            Name = "PageSpineCrease",
            Mesh = new BoxMesh { Size = new Vector3(0.10f, 0.006f, pageDepth - 0.08f) },
            MaterialOverride = MakePaperMaterial(new Color("ddd0b8"), roughness: 0.96f),
            Position = new Vector3(0f, 0.10f + EvaluateBookPageY(0f, pageHalfW, pageThickness) + 0.004f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        book.AddChild(new MeshInstance3D
        {
            Name = "PageCompassRing",
            Mesh = BuildConformingPageRingMesh(pageHalfW, pageThickness, 3.30f, 3.40f, 1.92f, 2.02f, -0.05f),
            MaterialOverride = inkLineMat,
            Position = new Vector3(0f, 0.10f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        book.AddChild(new MeshInstance3D
        {
            Name = "PageInnerRing",
            Mesh = BuildConformingPageRingMesh(pageHalfW, pageThickness, 1.02f, 1.10f, 0.92f, 1.00f, -0.05f),
            MaterialOverride = inkLineMat,
            Position = new Vector3(0f, 0.10f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        // 书页远端边缘点缀几片薄薄的立体书“折纸草丘”立片（底部精准落于拱形书页表面）
        var popHillMat = MakePaperMaterial(new Color("a8bf95"), roughness: 0.93f);
        var popHillMat2 = MakePaperMaterial(new Color("bad0a8"), roughness: 0.93f);
        foreach (var (px, pz, sx, sy, rotY, alt) in new[]
        {
            (-3.2f, -2.52f, 1.35f, 0.52f,  10f, false),
            (-1.7f, -2.65f, 1.15f, 0.40f,   5f, true),
            ( 1.8f, -2.64f, 1.20f, 0.44f,  -6f, true),
            ( 3.2f, -2.50f, 1.35f, 0.54f, -11f, false)
        })
        {
            var baseY = 0.10f + EvaluateBookPageY(px, pageHalfW, pageThickness);
            var hill = new MeshInstance3D
            {
                Name = "PopupPageHill",
                Mesh = Facet(new CylinderMesh { TopRadius = 0.24f, BottomRadius = sx * 0.55f, Height = sy, RadialSegments = 5 }, new Vector3(1f, 1f, 0.16f)),
                MaterialOverride = alt ? popHillMat2 : popHillMat,
                Position = new Vector3(px, baseY + sy * 0.44f, pz),
                RotationDegrees = new Vector3(0f, rotY, 0f)
            };
            book.AddChild(hill);
        }

        // 从前书脊垂落到木桌上的灰玫燕尾丝带书签
        var ribbon = new MeshInstance3D
        {
            Name = "RoseBookmarkRibbon",
            Mesh = new BoxMesh { Size = new Vector3(0.32f, 0.022f, 1.25f) },
            MaterialOverride = roseMat,
            Position = new Vector3(-0.08f, 0.08f, depth * 0.5f + 0.36f),
            RotationDegrees = new Vector3(8f, -9f, 0f)
        };
        book.AddChild(ribbon);

        return book;
    }

    private static ArrayMesh BuildArchedPagesTopMesh(float halfW, float depth, float thickness)
    {
        const int segX = 32;
        const int segZ = 6;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var z0 = -depth * 0.5f;
        var dz = depth / segZ;
        var dx = (halfW * 2f) / segX;

        for (var iz = 0; iz < segZ; iz++)
        {
            var za = z0 + iz * dz;
            var zb = za + dz;
            for (var ix = 0; ix < segX; ix++)
            {
                var xa = -halfW + ix * dx;
                var xb = xa + dx;
                var p00 = new Vector3(xa, EvaluateBookPageY(xa, halfW, thickness), za);
                var p10 = new Vector3(xb, EvaluateBookPageY(xb, halfW, thickness), za);
                var p01 = new Vector3(xa, EvaluateBookPageY(xa, halfW, thickness), zb);
                var p11 = new Vector3(xb, EvaluateBookPageY(xb, halfW, thickness), zb);

                var n1 = (p10 - p00).Cross(p11 - p00).Normalized();
                if (n1.Y < 0f) n1 = -n1;

                AddTri(st, p00, p10, p11, n1);
                AddTri(st, p00, p11, p01, n1);
            }
        }

        return st.Commit();
    }

    private static ArrayMesh BuildArchedPagesSkirtMesh(float halfW, float depth, float thickness)
    {
        const int segX = 32;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var zFront = depth * 0.5f;
        var zBack = -depth * 0.5f;
        var dx = (halfW * 2f) / segX;

        // 前后两道精确随书页弧度起伏的叠页切面
        for (var ix = 0; ix < segX; ix++)
        {
            var xa = -halfW + ix * dx;
            var xb = xa + dx;
            var ya = EvaluateBookPageY(xa, halfW, thickness);
            var yb = EvaluateBookPageY(xb, halfW, thickness);

            // 前侧 (+Z)
            AddQuad(st, new(xa, 0f, zFront), new(xb, 0f, zFront), new(xb, yb, zFront), new(xa, ya, zFront), Vector3.Back);
            // 后侧 (-Z)
            AddQuad(st, new(xb, 0f, zBack), new(xa, 0f, zBack), new(xa, ya, zBack), new(xb, yb, zBack), Vector3.Forward);
        }

        // 左右外沿叠页侧壁
        var edgeY = EvaluateBookPageY(halfW, halfW, thickness);
        AddQuad(st, new(-halfW, 0f, zBack), new(-halfW, 0f, zFront), new(-halfW, edgeY, zFront), new(-halfW, edgeY, zBack), Vector3.Left);
        AddQuad(st, new(halfW, 0f, zFront), new(halfW, 0f, zBack), new(halfW, edgeY, zBack), new(halfW, edgeY, zFront), Vector3.Right);

        return st.Commit();
    }

    private static ArrayMesh BuildConformingPageRingMesh(
        float pageHalfW,
        float pageThickness,
        float rxIn,
        float rxOut,
        float rzIn,
        float rzOut,
        float zCenter)
    {
        const int segs = 64;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        for (var i = 0; i < segs; i++)
        {
            var a0 = i / (float)segs * Mathf.Tau;
            var a1 = (i + 1) / (float)segs * Mathf.Tau;
            var c0 = MathF.Cos(a0);
            var s0 = MathF.Sin(a0);
            var c1 = MathF.Cos(a1);
            var s1 = MathF.Sin(a1);

            var pIn0 = new Vector3(c0 * rxIn, EvaluateBookPageY(c0 * rxIn, pageHalfW, pageThickness) + 0.006f, zCenter + s0 * rzIn);
            var pOut0 = new Vector3(c0 * rxOut, EvaluateBookPageY(c0 * rxOut, pageHalfW, pageThickness) + 0.006f, zCenter + s0 * rzOut);
            var pOut1 = new Vector3(c1 * rxOut, EvaluateBookPageY(c1 * rxOut, pageHalfW, pageThickness) + 0.006f, zCenter + s1 * rzOut);
            var pIn1 = new Vector3(c1 * rxIn, EvaluateBookPageY(c1 * rxIn, pageHalfW, pageThickness) + 0.006f, zCenter + s1 * rzIn);

            AddTri(st, pIn0, pOut0, pOut1, Vector3.Up);
            AddTri(st, pIn0, pOut1, pIn1, Vector3.Up);
        }

        return st.Commit();
    }

    private static void AddTri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 normal)
    {
        st.SetNormal(normal);
        st.SetUV(new Vector2(a.X, a.Z));
        st.AddVertex(a);
        st.SetNormal(normal);
        st.SetUV(new Vector2(b.X, b.Z));
        st.AddVertex(b);
        st.SetNormal(normal);
        st.SetUV(new Vector2(c.X, c.Z));
        st.AddVertex(c);
    }

    private static void AddQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
    {
        AddTri(st, a, b, c, normal);
        AddTri(st, a, c, d, normal);
    }

    // ───────────────────────────── 角色木雕棋子 & 热气球 ─────────────────────────────

    public static string? ResolveCharacterPiecePath(string? characterCode)
    {
        if (string.IsNullOrWhiteSpace(characterCode))
        {
            return null;
        }

        if (!PieceSlugByCode.TryGetValue(characterCode.Trim(), out var slug))
        {
            return null;
        }

        var path = $"{PieceDir}{slug}.glb";
        return ResourceLoader.Exists(path) ? path : null;
    }

    public static Node3D BuildCharacterPiece(string? characterCode, float targetHeight = 0.55f)
    {
        var root = new Node3D { Name = $"CharacterPiece_{characterCode ?? "RANDOM"}" };
        var holder = new Node3D { Name = "PieceHolder" };
        root.AddChild(holder);

        var path = ResolveCharacterPiecePath(characterCode);
        if (path != null && GD.Load<PackedScene>(path) is { } packed)
        {
            var inst = packed.Instantiate<Node3D>();
            holder.AddChild(inst);
            ConfigureWoodPieceMaterials(inst);
        }
        else
        {
            BuildMysteryWoodPony(holder);
        }

        var bounds = ComputeLocalBounds(holder);
        var rawHeight = MathF.Max(0.01f, bounds.Size.Y);
        var scale = targetHeight / rawHeight;
        var centerX = bounds.Position.X + bounds.Size.X * 0.5f;
        var centerZ = bounds.Position.Z + bounds.Size.Z * 0.5f;
        var minY = bounds.Position.Y;

        holder.Scale = Vector3.One * scale;
        holder.Position = new Vector3(-centerX * scale, -minY * scale, -centerZ * scale);
        return root;
    }

    public static Node3D BuildBalloon(float targetHeight, out BalloonMetrics metrics)
    {
        var root = new Node3D { Name = "PapercraftBalloon" };
        var modelHolder = new Node3D { Name = "ModelHolder" };
        root.AddChild(modelHolder);

        var loadedAny = false;
        for (var i = 1; i <= BalloonPartCount; i++)
        {
            var path = $"{BalloonDir}part{i:00}.glb";
            if (!ResourceLoader.Exists(path))
            {
                continue;
            }

            var packed = GD.Load<PackedScene>(path);
            if (packed == null)
            {
                continue;
            }

            var part = packed.Instantiate<Node3D>();
            part.Name = $"Part{i:00}";
            modelHolder.AddChild(part);
            PolishPaperMaterials(part);
            loadedAny = true;
        }

        if (!loadedAny)
        {
            BuildFallbackPaperBalloon(modelHolder);
        }

        var bounds = ComputeLocalBounds(modelHolder);
        var rawHeight = MathF.Max(0.01f, bounds.Size.Y);
        var scale = targetHeight / rawHeight;
        var centerX = bounds.Position.X + bounds.Size.X * 0.5f;
        var centerZ = bounds.Position.Z + bounds.Size.Z * 0.5f;
        var minY = bounds.Position.Y;

        modelHolder.Scale = Vector3.One * scale;
        modelHolder.Position = new Vector3(-centerX * scale, -minY * scale, -centerZ * scale);

        var scaledWidth = MathF.Max(bounds.Size.X, bounds.Size.Z) * scale;
        metrics = new BalloonMetrics(
            Height: targetHeight,
            Width: scaledWidth,
            BasketRimY: targetHeight * 0.16f,
            BasketRadius: scaledWidth * 0.19f,
            EnvelopeCenterY: targetHeight * 0.64f,
            EnvelopeRadius: scaledWidth * 0.48f);

        var burner = new OmniLight3D
        {
            Name = "BurnerGlow",
            Position = new Vector3(0f, targetHeight * 0.36f, 0f),
            LightColor = new Color("ffcf86"),
            LightEnergy = 0f,
            OmniRange = targetHeight * 1.15f,
            OmniAttenuation = 1.6f,
            ShadowEnabled = false
        };
        root.AddChild(burner);

        return root;
    }

    public static Node3D MountCharacterInBalloon(Node3D balloon, BalloonMetrics metrics, string? characterCode)
    {
        var passenger = new Node3D { Name = "BalloonPassenger" };
        var pieceHeight = metrics.Height * 0.30f;
        var piece = BuildCharacterPiece(characterCode, pieceHeight);
        passenger.AddChild(piece);
        passenger.Position = new Vector3(0f, metrics.Height * 0.048f, metrics.BasketRadius * 0.08f);
        balloon.AddChild(passenger);
        return passenger;
    }

    /// <summary>
    /// 构建与前序房间页风格一致的 3D 折纸板角色立牌（原底枢轴在 Y=0 折痕底面，可直接插进书页凹槽轨道！）：
    /// - 奶油厚纸板三瓣拱顶轮廓 + 干枯玫瑰色立体纸框 + 双色折纸梯形底座 + 底部圆榫滑销
    /// - 正反卡面微凹镶嵌在立体纸框之内，确保清晰可读同时极具手工折纸实体感。
    /// </summary>
    public static Node3D BuildCardNode(
        Texture2D? frontTex,
        Texture2D? backTex,
        float width,
        float height,
        float thickness,
        out ShaderMaterial frontMaterial)
    {
        var card = new Node3D { Name = "PaperStandee3D" };

        frontMaterial = new ShaderMaterial { Shader = GetCardFaceShader() };
        if (frontTex != null)
        {
            frontMaterial.SetShaderParameter("card_tex", frontTex);
        }

        frontMaterial.SetShaderParameter("grayscale", 0f);
        frontMaterial.SetShaderParameter("highlight", 0f);
        frontMaterial.SetShaderParameter("dim_amount", 0f);
        frontMaterial.SetShaderParameter("alpha", 1f);

        var backMat = new StandardMaterial3D
        {
            AlbedoTexture = backTex ?? frontTex,
            AlbedoColor = new Color("f7f3ec"),
            Roughness = 0.88f,
            Metallic = 0f,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha
        };

        if (ResourceLoader.Exists(CardStandeeFrameGlbPath) && GD.Load<PackedScene>(CardStandeeFrameGlbPath) is { } standeeScene)
        {
            var frame = standeeScene.Instantiate<Node3D>();
            frame.Name = "StandeeFrame3D";
            card.AddChild(frame);
            PolishStandeeMaterials(frame);

            // 卡面内嵌在干枯玫瑰色立体纸框中（底部离折痕底座 0.145，中心 Y = 0.825，Z 紧贴厚纸板正面且略凹于玫瑰纸框）
            const float artW = 0.90f;
            const float artH = 1.32f;
            const float artCenterY = 0.825f;
            const float faceZ = 0.0245f;

            card.AddChild(new MeshInstance3D
            {
                Name = "FrontFace",
                Mesh = new QuadMesh { Size = new Vector2(artW, artH) },
                MaterialOverride = frontMaterial,
                Position = new Vector3(0f, artCenterY, faceZ),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });

            card.AddChild(new MeshInstance3D
            {
                Name = "BackFace",
                Mesh = new QuadMesh { Size = new Vector2(artW, artH) },
                MaterialOverride = backMat,
                Position = new Vector3(0f, artCenterY, -faceZ),
                RotationDegrees = new Vector3(0f, 180f, 0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });

            return card;
        }

        // 无 GLB 降级保护（仍保持底面 Y=0 枢轴）
        var edgeMat = MakePaperMaterial(new Color("f4ece0"), roughness: 0.92f);
        card.AddChild(new MeshInstance3D
        {
            Name = "CardBody",
            Mesh = new BoxMesh { Size = new Vector3(width, height, thickness) },
            MaterialOverride = edgeMat,
            Position = new Vector3(0f, height * 0.5f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        });

        var insetW = width * 0.90f;
        var insetH = height * 0.90f;
        card.AddChild(new MeshInstance3D
        {
            Name = "FrontFace",
            Mesh = new QuadMesh { Size = new Vector2(insetW, insetH) },
            MaterialOverride = frontMaterial,
            Position = new Vector3(0f, height * 0.5f, thickness * 0.5f + 0.0015f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        card.AddChild(new MeshInstance3D
        {
            Name = "BackFace",
            Mesh = new QuadMesh { Size = new Vector2(insetW, insetH) },
            MaterialOverride = backMat,
            Position = new Vector3(0f, height * 0.5f, -(thickness * 0.5f + 0.0015f)),
            RotationDegrees = new Vector3(0f, 180f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        return card;
    }

    private static void PolishStandeeMaterials(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is MeshInstance3D mi && mi.Mesh != null)
            {
                mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.On;
                var isGold = mi.Name.ToString().Contains("Gold", StringComparison.OrdinalIgnoreCase)
                    || mi.Name.ToString().Contains("Collar", StringComparison.OrdinalIgnoreCase);
                for (var s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
                {
                    if (mi.GetActiveMaterial(s) is StandardMaterial3D std)
                    {
                        var dup = (StandardMaterial3D)std.Duplicate();
                        dup.VertexColorUseAsAlbedo = true;
                        dup.Roughness = isGold ? 0.42f : MathF.Max(dup.Roughness, 0.90f);
                        mi.SetSurfaceOverrideMaterial(s, dup);
                    }
                }
            }

            PolishStandeeMaterials(child);
        }
    }

    public static Node3D BuildPaperCloud(RandomNumberGenerator rng, float size, Color body, Color top)
    {
        var cloud = new Node3D { Name = "PaperCloud" };
        var count = rng.RandiRange(5, 8);
        for (var i = 0; i < count; i++)
        {
            var u = count == 1 ? 0f : (float)i / (count - 1) * 2f - 1f;
            var r = size * (0.42f + (1f - MathF.Abs(u)) * 0.38f) * rng.RandfRange(0.85f, 1.15f);
            var pos = new Vector3(
                u * size * 1.25f,
                r * 0.25f + rng.RandfRange(-0.05f, 0.12f) * size,
                rng.RandfRange(-0.35f, 0.35f) * size);
            var ball = new SphereMesh { Radius = r, Height = r * 2f, RadialSegments = rng.RandiRange(7, 9), Rings = 5 };
            AddFacetedPart(
                cloud,
                ball,
                i % 2 == 0 ? body : top,
                pos,
                new Vector3(rng.RandfRange(-12f, 12f), rng.RandfRange(0f, 360f), rng.RandfRange(-12f, 12f)),
                new Vector3(1f, 0.72f, 1f),
                "Puff");
        }

        var baseMesh = new CylinderMesh
        {
            TopRadius = size * 1.08f,
            BottomRadius = size * 0.98f,
            Height = size * 0.14f,
            RadialSegments = 9,
            Rings = 1
        };
        AddFacetedPart(
            cloud,
            baseMesh,
            body.Darkened(0.03f),
            new Vector3(0f, -size * 0.02f, 0f),
            Vector3.Zero,
            new Vector3(1f, 1f, 0.45f),
            "Base");

        return cloud;
    }

    public static MeshInstance3D BuildSkyDome(Vector3 sunDirection, float radius = 600f)
    {
        var skyMat = new ShaderMaterial { Shader = GetSkyDomeShader() };
        skyMat.SetShaderParameter("top_col", new Color("5c99d9"));
        skyMat.SetShaderParameter("mid_col", new Color("9bc8ed"));
        skyMat.SetShaderParameter("hor_col", new Color("f5ecdc"));
        skyMat.SetShaderParameter("low_col", new Color("d6e3ea"));
        skyMat.SetShaderParameter("sun_dir", sunDirection.Normalized());
        skyMat.SetShaderParameter("dome_alpha", 1.0f);
        return new MeshInstance3D
        {
            Name = "PapercraftSkyDome",
            Mesh = new SphereMesh { Radius = radius, Height = radius * 2f, RadialSegments = 48, Rings = 24 },
            MaterialOverride = skyMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
    }

    public static StandardMaterial3D MakePaperMaterial(Color color, float roughness = 0.9f, float metallic = 0f, float emission = 0f)
    {
        var mat = new StandardMaterial3D
        {
            AlbedoColor = color,
            Roughness = roughness,
            Metallic = metallic,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.PerPixel
        };
        if (emission > 0.001f)
        {
            mat.EmissionEnabled = true;
            mat.Emission = color;
            mat.EmissionEnergyMultiplier = emission;
        }

        return mat;
    }

    private static void ConfigureWoodPieceMaterials(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is MeshInstance3D mesh && mesh.Mesh != null)
            {
                var mat = new StandardMaterial3D
                {
                    AlbedoColor = Colors.White,
                    VertexColorUseAsAlbedo = true,
                    Roughness = 0.86f,
                    Metallic = 0f,
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.PerPixel
                };
                for (var s = 0; s < mesh.Mesh.GetSurfaceCount(); s++)
                {
                    mesh.SetSurfaceOverrideMaterial(s, mat);
                }
            }

            ConfigureWoodPieceMaterials(child);
        }
    }

    private static void BuildMysteryWoodPony(Node3D parent)
    {
        var wood = MakePaperMaterial(new Color("d9be94"), roughness: 0.88f);
        var gold = MakePaperMaterial(new Color("c99a45"), roughness: 0.6f, metallic: 0.15f);
        parent.AddChild(new MeshInstance3D
        {
            Mesh = Facet(new SphereMesh { Radius = 0.22f, Height = 0.44f, RadialSegments = 8, Rings = 5 }, new Vector3(0.85f, 0.8f, 1.3f)),
            MaterialOverride = wood,
            Position = new Vector3(0f, 0.36f, 0f)
        });
        parent.AddChild(new MeshInstance3D
        {
            Mesh = Facet(new SphereMesh { Radius = 0.20f, Height = 0.40f, RadialSegments = 8, Rings = 5 }, Vector3.One),
            MaterialOverride = wood,
            Position = new Vector3(0f, 0.74f, 0.20f)
        });
        foreach (var sx in new[] { -0.09f, 0.09f })
        {
            foreach (var sz in new[] { -0.15f, 0.15f })
            {
                parent.AddChild(new MeshInstance3D
                {
                    Mesh = Facet(new CylinderMesh { TopRadius = 0.07f, BottomRadius = 0.085f, Height = 0.34f, RadialSegments = 7 }, Vector3.One),
                    MaterialOverride = wood,
                    Position = new Vector3(sx, 0.17f, sz)
                });
            }

            parent.AddChild(new MeshInstance3D
            {
                Mesh = Facet(new CylinderMesh { TopRadius = 0.015f, BottomRadius = 0.055f, Height = 0.16f, RadialSegments = 6 }, Vector3.One),
                MaterialOverride = wood,
                Position = new Vector3(sx * 1.4f, 0.94f, 0.14f)
            });
        }

        parent.AddChild(new MeshInstance3D
        {
            Mesh = Facet(new SphereMesh { Radius = 0.06f, Height = 0.12f, RadialSegments = 6, Rings = 4 }, Vector3.One),
            MaterialOverride = gold,
            Position = new Vector3(0f, 0.95f, 0.24f)
        });
    }

    private static void AddFacetedPart(
        Node3D parent,
        PrimitiveMesh source,
        Color color,
        Vector3 pos,
        Vector3 rotDeg,
        Vector3 scale,
        string name)
    {
        var mesh = new MeshInstance3D
        {
            Name = name,
            Mesh = Facet(source, scale),
            Position = pos,
            RotationDegrees = rotDeg,
            MaterialOverride = MakePaperMaterial(color, roughness: 0.94f, emission: 0.06f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        parent.AddChild(mesh);
    }

    private static ArrayMesh Facet(PrimitiveMesh source, Vector3 bakeScale)
    {
        var arrays = source.GetMeshArrays();
        var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
        var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (var i = 0; i + 2 < indices.Length; i += 3)
        {
            var a = vertices[indices[i]] * bakeScale;
            var b = vertices[indices[i + 1]] * bakeScale;
            var c = vertices[indices[i + 2]] * bakeScale;
            var fn = (b - a).Cross(c - a);
            if (fn.LengthSquared() < 1e-12f)
            {
                continue;
            }

            fn = fn.Normalized();
            var avgN = (normals[indices[i]] + normals[indices[i + 1]] + normals[indices[i + 2]]) / bakeScale;
            if (fn.Dot(avgN) < 0f)
            {
                fn = -fn;
            }

            st.SetNormal(fn);
            st.SetUV(new Vector2(a.X, a.Z));
            st.AddVertex(a);
            st.SetNormal(fn);
            st.SetUV(new Vector2(b.X, b.Z));
            st.AddVertex(b);
            st.SetNormal(fn);
            st.SetUV(new Vector2(c.X, c.Z));
            st.AddVertex(c);
        }

        return st.Commit();
    }

    private static void PolishPaperMaterials(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is MeshInstance3D mesh && mesh.Mesh != null)
            {
                for (var s = 0; s < mesh.Mesh.GetSurfaceCount(); s++)
                {
                    if (mesh.GetActiveMaterial(s) is StandardMaterial3D std)
                    {
                        var dup = (StandardMaterial3D)std.Duplicate();
                        dup.Roughness = MathF.Max(dup.Roughness, 0.86f);
                        dup.Metallic = MathF.Min(dup.Metallic, 0.08f);
                        mesh.SetSurfaceOverrideMaterial(s, dup);
                    }
                }
            }

            PolishPaperMaterials(child);
        }
    }

    private static void BuildFallbackPaperBalloon(Node3D parent)
    {
        var envMat = MakePaperMaterial(new Color("cfa79e"), roughness: 0.9f);
        var basketMat = MakePaperMaterial(new Color("c49c6e"), roughness: 0.92f);
        parent.AddChild(new MeshInstance3D
        {
            Mesh = Facet(new SphereMesh { Radius = 0.8f, Height = 1.6f, RadialSegments = 12, Rings = 7 }, new Vector3(1f, 1.15f, 1f)),
            MaterialOverride = envMat,
            Position = new Vector3(0f, 1.85f, 0f)
        });
        parent.AddChild(new MeshInstance3D
        {
            Mesh = Facet(new CylinderMesh { TopRadius = 0.28f, BottomRadius = 0.22f, Height = 0.42f, RadialSegments = 8 }, Vector3.One),
            MaterialOverride = basketMat,
            Position = new Vector3(0f, 0.21f, 0f)
        });
    }

    private static Aabb ComputeLocalBounds(Node3D root)
    {
        var hasBounds = false;
        var merged = new Aabb();
        var stack = new Stack<(Node Node, Transform3D Transform)>();
        stack.Push((root, Transform3D.Identity));
        while (stack.Count > 0)
        {
            var (node, xform) = stack.Pop();
            var current = node is Node3D n3 && node != root ? xform * n3.Transform : xform;
            if (node is MeshInstance3D mi && mi.Mesh != null)
            {
                var box = TransformAabb(current, mi.GetAabb());
                merged = hasBounds ? merged.Merge(box) : box;
                hasBounds = true;
            }

            foreach (var child in node.GetChildren())
            {
                stack.Push((child, current));
            }
        }

        return hasBounds ? merged : new Aabb(new Vector3(-0.5f, 0f, -0.5f), new Vector3(1f, 2f, 1f));
    }

    private static Aabb TransformAabb(Transform3D xform, Aabb box)
    {
        var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        var max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        for (var i = 0; i < 8; i++)
        {
            var corner = new Vector3(
                (i & 1) == 0 ? box.Position.X : box.End.X,
                (i & 2) == 0 ? box.Position.Y : box.End.Y,
                (i & 4) == 0 ? box.Position.Z : box.End.Z);
            var p = xform * corner;
            min = new Vector3(MathF.Min(min.X, p.X), MathF.Min(min.Y, p.Y), MathF.Min(min.Z, p.Z));
            max = new Vector3(MathF.Max(max.X, p.X), MathF.Max(max.Y, p.Y), MathF.Max(max.Z, p.Z));
        }

        return new Aabb(min, max - min);
    }

    private static Shader GetCardFaceShader()
    {
        return _cardFaceShader ??= new Shader
        {
            Code = @"
shader_type spatial;
render_mode cull_back, diffuse_burley, specular_disabled;

uniform sampler2D card_tex : source_color, filter_linear_mipmap;
uniform float grayscale : hint_range(0.0, 1.0) = 0.0;
uniform float highlight : hint_range(0.0, 1.0) = 0.0;
uniform float dim_amount : hint_range(0.0, 1.0) = 0.0;
uniform float alpha : hint_range(0.0, 1.0) = 1.0;

void fragment() {
    vec4 tex = texture(card_tex, UV);
    vec3 col = tex.rgb;
    float lum = dot(col, vec3(0.299, 0.587, 0.114));
    vec3 gray = vec3(lum * 0.86 + 0.07);
    col = mix(col, gray, grayscale);
    col = mix(col, col * vec3(0.78, 0.74, 0.70), dim_amount);

    vec2 edge = min(UV, 1.0 - UV);
    float border = 1.0 - smoothstep(0.014, 0.048, min(edge.x, edge.y));
    vec3 gold = vec3(0.92, 0.76, 0.42);
    col = mix(col, gold, border * highlight * 0.68);

    ALBEDO = col;
    ROUGHNESS = 0.94;
    EMISSION = col * (0.05 + highlight * 0.06);
    ALPHA = tex.a * alpha;
}
"
        };
    }

    private static Shader GetWarmWoodShader()
    {
        return _warmWoodShader ??= new Shader
        {
            Code = @"
shader_type spatial;
render_mode cull_back, diffuse_burley, specular_disabled;

varying vec3 world_pos;
void vertex() {
    world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
    float z = world_pos.z;
    float x = world_pos.x;
    float plank_id = floor(z / 1.45);
    float plank_frac = fract(z / 1.45);
    float seam = smoothstep(0.0, 0.022, plank_frac) * smoothstep(1.0, 0.978, plank_frac);

    float wave = sin(z * 11.0 + sin(x * 0.45 + plank_id * 2.7) * 2.4) * 0.5 + 0.5;
    float fine = sin(z * 34.0 + x * 0.7 + plank_id * 5.1) * 0.5 + 0.5;
    float tint = fract(sin(plank_id * 12.9898) * 43758.5453) * 0.08 - 0.04;

    vec3 wood_a = vec3(0.67, 0.49, 0.34);
    vec3 wood_b = vec3(0.74, 0.57, 0.41);
    vec3 col = mix(wood_a, wood_b, wave * 0.65 + fine * 0.35) + vec3(tint, tint * 0.85, tint * 0.65);
    col *= mix(0.76, 1.0, seam);

    ALBEDO = col;
    ROUGHNESS = 0.89;
    METALLIC = 0.0;
}
"
        };
    }

    private static Shader GetSkyDomeShader()
    {
        return _skyDomeShader ??= new Shader
        {
            Code = @"
shader_type spatial;
render_mode unshaded, cull_front, fog_disabled, shadows_disabled, depth_draw_never, blend_mix;
uniform vec3 top_col : source_color;
uniform vec3 mid_col : source_color;
uniform vec3 hor_col : source_color;
uniform vec3 low_col : source_color;
uniform vec3 sun_dir;
uniform float dome_alpha : hint_range(0.0, 1.0) = 1.0;
varying vec3 dir;
void vertex() { dir = normalize(VERTEX); }
void fragment() {
    float h = dir.y;
    vec3 c = mix(hor_col, mid_col, smoothstep(0.0, 0.18, h));
    c = mix(c, top_col, smoothstep(0.14, 0.65, h));
    c = mix(c, low_col, smoothstep(0.0, -0.22, h));
    float s = max(dot(normalize(dir), normalize(sun_dir)), 0.0);
    c += vec3(1.0, 0.89, 0.68) * (pow(s, 6.0) * 0.16 + pow(s, 52.0) * 0.22);
    ALBEDO = c;
    ALPHA = dome_alpha;
}
"
        };
    }
}
