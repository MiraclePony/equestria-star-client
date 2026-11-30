using System;
using EquestriaStar.State;
using Godot;

namespace EquestriaStar.UI;

/// <summary>
/// 选角页：
/// - 3D 全屏平放立体书桌面舞台（精装立体书摊开在暖阳木桌上，角色卡与热气球从书页上立体立起）；
/// - 鼠标悬停到任意角色卡时，右侧优雅滑出高清原画卡面 + 清晰六维数值 + 特权技能与角色介绍面板；
/// - 保留原有 .tscn 节点路径（CarouselScroll / ConfirmButton / CardNameLabel 等），确保全部回归测试零影响。
/// </summary>
public partial class CharacterSelectScreen
{
    private static readonly Rect2 SpreadPage = new(120, 50, 1690, 912);

    private CharacterRingStage? _ringStage;
    private Control? _bookStageLayer;
    private Control? _rootMarginLayer;
    private Control? _playerBookmarkLayer;

    // 悬停角色详情与技能检视浮卡
    private PanelContainer? _hoverInspector;
    private TextureRect? _inspectorCardImage;
    private Label? _inspectorNameLabel;
    private Label? _inspectorIdentityLabel;
    private EntryBook.Tag? _inspectorStatusTag;
    private GridContainer? _inspectorStatsGrid;
    private Label? _inspectorSkillTitleLabel;
    private Label? _inspectorSkillDescLabel;
    private Label? _inspectorBioLabel;
    private Tween? _inspectorTween;
    private int _inspectedIndex = -1;

    public CharacterRingStage? RingStage => _ringStage;

    public string TransitionCharacterCode =>
        !string.IsNullOrWhiteSpace(_ringStage?.ConfirmedCharacterCode)
            ? _ringStage!.ConfirmedCharacterCode
            : (_options.Count > 0 && _currentIndex >= 0 && _currentIndex < _options.Count ? _options[_currentIndex].Code : "");

    public string TransitionCharacterName =>
        !string.IsNullOrWhiteSpace(_ringStage?.ConfirmedCharacterName)
            ? _ringStage!.ConfirmedCharacterName
            : (_options.Count > 0 && _currentIndex >= 0 && _currentIndex < _options.Count ? _options[_currentIndex].Name : "");

    private void ApplyBookStyle()
    {
        var hasSelectBg = ResourceLoader.Exists("res://assets/art/ui/entry_book/bg/select.png");
        var stage = EntryBook.BuildStage(this, hasSelectBg ? "select" : "lobby");

        // 页眉：小标志 | 选择角色（加一层柔和暖纸浮签，在蓝天云端背景上清晰优雅）
        var headPill = new PanelContainer { Name = "HeaderTitlePill", MouseFilter = MouseFilterEnum.Ignore };
        headPill.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(EntryBook.PaperLight, 0.86f),
            BorderColor = new Color("d3be9e", 0.90f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 24,
            CornerRadiusTopRight = 24,
            CornerRadiusBottomLeft = 24,
            CornerRadiusBottomRight = 24,
            ContentMarginLeft = 20,
            ContentMarginRight = 24,
            ContentMarginTop = 10,
            ContentMarginBottom = 10,
            ShadowColor = new Color(0.28f, 0.19f, 0.12f, 0.14f),
            ShadowSize = 10,
            ShadowOffset = new Vector2(0, 3),
            AntiAliasing = true
        });
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        head.AddThemeConstantOverride("separation", 14);
        var crest = EntryBook.Crest(184, 21);
        crest.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        head.AddChild(crest);
        head.AddChild(EntryBook.MakeLabel("|", 30, EntryBook.InkSoft));
        head.AddChild(EntryBook.MakeLabel("选择角色", 34, EntryBook.Ink, EntryBook.TitleFont));
        headPill.AddChild(head);
        EntryBook.AddAt(stage, headPill, new Rect2(38, 22, 430, 74));

        var rootMargin = GetNode<MarginContainer>("RootMargin");
        EntryBook.PlaceOnStage(rootMargin, new Rect2(40, 26, 1840, 1020));
        rootMargin.MouseFilter = MouseFilterEnum.Ignore;
        rootMargin.AddThemeConstantOverride("margin_left", 16);
        rootMargin.AddThemeConstantOverride("margin_right", 16);
        rootMargin.AddThemeConstantOverride("margin_top", 4);
        rootMargin.AddThemeConstantOverride("margin_bottom", 8);

        var layout = GetNode<VBoxContainer>("RootMargin/Layout");
        layout.MouseFilter = MouseFilterEnum.Ignore;
        layout.AddThemeConstantOverride("separation", 4);

        EntryBook.StyleLabel(_countdownLabel, 24, EntryBook.Ink, EntryBook.TitleFont);
        _countdownLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _countdownLabel.CustomMinimumSize = new Vector2(0, 32);
        EntryBook.StyleLabel(_selectionStateLabel, 17, EntryBook.InkSoft);
        _selectionStateLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _selectionStateLabel.CustomMinimumSize = new Vector2(0, 24);

        foreach (var arrow in new[] { _leftButton, _rightButton })
        {
            EntryBook.StyleCapsule(arrow, EntryBook.CapsuleKind.Warm, 64, 34);
            arrow.CustomMinimumSize = new Vector2(64, 64);
            arrow.OffsetTop = -32;
            arrow.OffsetBottom = 32;
            if (arrow.GetThemeStylebox("normal") is StyleBoxFlat)
            {
                foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" })
                {
                    if (arrow.GetThemeStylebox(state) is StyleBox box)
                    {
                        box.ContentMarginLeft = 0;
                        box.ContentMarginRight = 0;
                    }
                }
            }
        }

        _leftButton.OffsetLeft = 4;
        _leftButton.OffsetRight = 68;
        _rightButton.OffsetLeft = -68;
        _rightButton.OffsetRight = -4;

        EntryBook.StyleLabel(_cardNameLabel, 30, EntryBook.Ink, EntryBook.TitleFont);
        _cardNameLabel.HorizontalAlignment = HorizontalAlignment.Center;
        var confirmRow = GetNode<HBoxContainer>("RootMargin/Layout/ConfirmRow");
        confirmRow.MouseFilter = MouseFilterEnum.Ignore;
        confirmRow.Alignment = BoxContainer.AlignmentMode.Center;
        EntryBook.StyleCapsule(_confirmButton, EntryBook.CapsuleKind.Primary, 56, 25);
        _confirmButton.CustomMinimumSize = new Vector2(340, 56);
        EntryBook.StyleLabel(_networkStatusLabel, 16, EntryBook.InfoInk);
        _networkStatusLabel.HorizontalAlignment = HorizontalAlignment.Center;

        var bookmark = EntryBook.PlayerBookmark(Session.GetPlayerName(), null);
        AddChild(bookmark);
        EntryBook.PlaceOnStage(bookmark, new Rect2(1590, 0, 300, 140));
        _bookStageLayer = stage;
        _rootMarginLayer = rootMargin;
        _playerBookmarkLayer = bookmark;

        // 实机窗口模式：铺开全屏 3D 平放立体书桌面舞台 + 右侧悬停高清卡面与技能介绍面板
        if (CharacterRingStage.CanRun(this))
        {
            // 隐藏旧版平面竖放书页底图（保留 stage 上的页眉徽章）
            if (GetNodeOrNull<CanvasItem>("BookBackdrop") is { } oldBackdrop) oldBackdrop.Visible = false;
            if (GetNodeOrNull<CanvasItem>("BookBackdropTint") is { } oldTint) oldTint.Visible = false;
            if (stage.GetNodeOrNull<CanvasItem>("Book") is { } oldBook) oldBook.Visible = false;

            _carouselFrame.MouseFilter = MouseFilterEnum.Ignore;
            _carouselFrame.ClipContents = false;
            _carouselScroll.Modulate = new Color(1f, 1f, 1f, 0f);
            _carouselScroll.MouseFilter = MouseFilterEnum.Ignore;

            _ringStage = new CharacterRingStage();
            AddChild(_ringStage);
            // 放到最底层（在 BookStage 页眉与 RootMargin 控件之下），但全屏铺满并接收除按钮外的所有悬停/拖拽/点击事件！
            MoveChild(_ringStage, 0);
            _ringStage.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

            _ringStage.CardSelectedByUser += index =>
            {
                if (_active && !IsCarouselLocked())
                {
                    SelectIndex(index, true);
                }
            };
            _ringStage.WheelStepped += dir =>
            {
                if (_active && !IsCarouselLocked())
                {
                    MoveSelection(dir);
                }
            };
            _ringStage.CardHoveredChanged += OnRingCardHoveredChanged;
            _ringStage.IntroRevealProgressChanged += OnRingIntroRevealProgressChanged;

            // 为顶部倒计时与底部按钮区衬一层柔和半透明暖纸胶囊，在开阔云天和木桌上始终清晰易读
            AddTopStatusBackdrop(stage);
            AddBottomActionBackdrop(stage);
            BuildHoverInspector();

            // 翻页期间先将 2D 浮签透明隐藏，让翻页背面呈现纯净无遮挡的 3D 俯视摊开书页；等书本放平后再柔和渐入！
            ApplyOverlayUiAlpha(CharacterRingStage.ForcedIntroTime.HasValue ? 1f : 0f);
        }
        else
        {
            EntryBook.Footer(stage, SpreadPage);
        }
    }

    private static void AddTopStatusBackdrop(Control stage)
    {
        var topPill = new Panel { Name = "TopStatusPill", MouseFilter = MouseFilterEnum.Ignore };
        topPill.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(EntryBook.PaperLight, 0.84f),
            BorderColor = new Color("d3be9e", 0.9f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 24,
            CornerRadiusTopRight = 24,
            CornerRadiusBottomLeft = 24,
            CornerRadiusBottomRight = 24,
            ShadowColor = new Color(0.28f, 0.19f, 0.12f, 0.14f),
            ShadowSize = 10,
            ShadowOffset = new Vector2(0, 3),
            AntiAliasing = true
        });
        EntryBook.AddAt(stage, topPill, new Rect2(710, 22, 500, 74));
    }

    private static void AddBottomActionBackdrop(Control stage)
    {
        var botPill = new Panel { Name = "BottomActionPill", MouseFilter = MouseFilterEnum.Ignore };
        botPill.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(EntryBook.PaperLight, 0.86f),
            BorderColor = new Color("d3be9e", 0.9f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 28,
            CornerRadiusTopRight = 28,
            CornerRadiusBottomLeft = 28,
            CornerRadiusBottomRight = 28,
            ShadowColor = new Color(0.28f, 0.19f, 0.12f, 0.18f),
            ShadowSize = 12,
            ShadowOffset = new Vector2(0, 4),
            AntiAliasing = true
        });
        EntryBook.AddAt(stage, botPill, new Rect2(720, 916, 480, 134));
    }

    /// <summary>
    /// 鼠标移到 3D 角色卡上时在右侧滑出的高清角色卡面 + 技能特权 + 角色介绍浮卡（全程 MouseFilter.Ignore，不抢鼠标）。
    /// </summary>
    private void BuildHoverInspector()
    {
        _hoverInspector = new PanelContainer
        {
            Name = "CharacterHoverInspector",
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false,
            ZIndex = 12,
            Modulate = new Color(1f, 1f, 1f, 0f)
        };
        _hoverInspector.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(EntryBook.PaperLight, 0.96f),
            BorderColor = new Color("c9a97c"),
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 4,
            CornerRadiusTopLeft = 24,
            CornerRadiusTopRight = 24,
            CornerRadiusBottomLeft = 24,
            CornerRadiusBottomRight = 24,
            ContentMarginLeft = 20,
            ContentMarginRight = 20,
            ContentMarginTop = 18,
            ContentMarginBottom = 18,
            ShadowColor = new Color(0.24f, 0.16f, 0.10f, 0.28f),
            ShadowSize = 20,
            ShadowOffset = new Vector2(0, 8),
            AntiAliasing = true
        });
        AddChild(_hoverInspector);
        EntryBook.PlaceOnStage(_hoverInspector, new Rect2(1402, 148, 484, 728));

        var outer = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        outer.AddThemeConstantOverride("separation", 14);
        _hoverInspector.AddChild(outer);

        // 上半部分：左侧高清无变形原画卡面 + 右侧角色名、身份、占用状态与六维面板
        var topRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        topRow.AddThemeConstantOverride("separation", 16);
        outer.AddChild(topRow);

        var cardWrap = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(198, 294) };
        cardWrap.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = EntryBook.Parchment,
            BorderColor = new Color("c9a97c"),
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 3,
            CornerRadiusTopLeft = 12,
            CornerRadiusTopRight = 12,
            CornerRadiusBottomLeft = 12,
            CornerRadiusBottomRight = 12,
            ContentMarginLeft = 4,
            ContentMarginRight = 4,
            ContentMarginTop = 4,
            ContentMarginBottom = 4
        });
        _inspectorCardImage = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore
        };
        cardWrap.AddChild(_inspectorCardImage);
        topRow.AddChild(cardWrap);

        var metaCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        metaCol.AddThemeConstantOverride("separation", 8);
        topRow.AddChild(metaCol);

        _inspectorNameLabel = EntryBook.MakeLabel("", 28, EntryBook.Ink, EntryBook.TitleFont);
        metaCol.AddChild(_inspectorNameLabel);

        _inspectorIdentityLabel = EntryBook.MakeLabel("", 16, EntryBook.InkSoft, EntryBook.BoldFont);
        _inspectorIdentityLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        metaCol.AddChild(_inspectorIdentityLabel);

        _inspectorStatusTag = new EntryBook.Tag(30f, 14, 110f);
        metaCol.AddChild(_inspectorStatusTag);

        metaCol.AddChild(EntryBook.Rule(1.5f, new Color(EntryBook.Rose, 0.65f)));

        _inspectorStatsGrid = new GridContainer { Columns = 2, MouseFilter = MouseFilterEnum.Ignore };
        _inspectorStatsGrid.AddThemeConstantOverride("h_separation", 8);
        _inspectorStatsGrid.AddThemeConstantOverride("v_separation", 8);
        metaCol.AddChild(_inspectorStatsGrid);

        // 下半部分：清晰大字「特权技能卡片」+ 角色背景介绍
        var skillBox = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        skillBox.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color("f4e6cb"),
            BorderColor = new Color("d2b17a"),
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 3,
            CornerRadiusTopLeft = 16,
            CornerRadiusTopRight = 16,
            CornerRadiusBottomLeft = 16,
            CornerRadiusBottomRight = 16,
            ContentMarginLeft = 16,
            ContentMarginRight = 16,
            ContentMarginTop = 12,
            ContentMarginBottom = 14
        });
        outer.AddChild(skillBox);

        var skillVbox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        skillVbox.AddThemeConstantOverride("separation", 6);
        skillBox.AddChild(skillVbox);

        var skillHead = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        skillHead.AddThemeConstantOverride("separation", 8);
        skillHead.AddChild(EntryBook.MakeIcon("star", 20, EntryBook.Gold));
        _inspectorSkillTitleLabel = EntryBook.MakeLabel("", 21, new Color("7d5524"), EntryBook.TitleFont);
        skillHead.AddChild(_inspectorSkillTitleLabel);
        skillVbox.AddChild(skillHead);

        _inspectorSkillDescLabel = EntryBook.MakeLabel("", 18, EntryBook.Ink, EntryBook.BoldFont);
        _inspectorSkillDescLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        skillVbox.AddChild(_inspectorSkillDescLabel);

        // 角色简介
        var bioBox = new PanelContainer { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        bioBox.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(EntryBook.Parchment, 0.72f),
            BorderColor = new Color("dacbb4"),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 14,
            CornerRadiusTopRight = 14,
            CornerRadiusBottomLeft = 14,
            CornerRadiusBottomRight = 14,
            ContentMarginLeft = 14,
            ContentMarginRight = 14,
            ContentMarginTop = 10,
            ContentMarginBottom = 10
        });
        outer.AddChild(bioBox);

        var bioCol = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        bioCol.AddThemeConstantOverride("separation", 4);
        bioBox.AddChild(bioCol);
        bioCol.AddChild(EntryBook.MakeLabel("角色介绍", 15, EntryBook.InkSoft, EntryBook.BoldFont));
        _inspectorBioLabel = EntryBook.MakeLabel("", 16, EntryBook.Ink, EntryBook.BodyFont);
        _inspectorBioLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        bioCol.AddChild(_inspectorBioLabel);

        var tip = EntryBook.MakeLabel("点击卡牌旋转选中 · 拖动桌面旋转大圆环", 14, EntryBook.InkSoft, EntryBook.BodyFont, HorizontalAlignment.Center);
        outer.AddChild(tip);
    }

    private void OnRingCardHoveredChanged(int hoveredIndex)
    {
        if (_hoverInspector == null || !GodotObject.IsInstanceValid(_hoverInspector))
        {
            return;
        }

        _inspectedIndex = hoveredIndex;
        if (hoveredIndex < 0 || hoveredIndex >= _options.Count)
        {
            AnimateHoverInspector(false);
            return;
        }

        PopulateHoverInspector(hoveredIndex);
        AnimateHoverInspector(true);
    }

    private void PopulateHoverInspector(int index)
    {
        if (_hoverInspector == null || index < 0 || index >= _options.Count)
        {
            return;
        }

        var option = _options[index];
        var lore = PapercraftBalloonKit.GetCharacterLore(option.Code, option.Name);
        var occupancy = _room == null
            ? CharacterOccupancy.Available
            : CharacterSelectionModel.GetOccupancy(_room, option.CharacterId, CurrentUserId);

        _inspectorCardImage!.Texture = ResourceLoader.Exists(option.AssetPath)
            ? GD.Load<Texture2D>(option.AssetPath)
            : PapercraftBalloonKit.LoadCardBack();
        _inspectorCardImage.Modulate = occupancy.IsSelectedByOther ? new Color(0.75f, 0.75f, 0.75f, 0.92f) : Colors.White;

        _inspectorNameLabel!.Text = lore.Name;
        _inspectorIdentityLabel!.Text = lore.Identity;

        if (option.IsRandom)
        {
            _inspectorStatusTag!.Set(EntryBook.TagKind.Owner, "随机分配");
        }
        else if (occupancy.IsSelectedByCurrentUser)
        {
            _inspectorStatusTag!.Set(EntryBook.TagKind.Ready, "你已选择");
        }
        else if (occupancy.IsSelectedByOther)
        {
            _inspectorStatusTag!.Set(EntryBook.TagKind.Playing, $"已被 {occupancy.OtherNickname} 选择");
        }
        else
        {
            _inspectorStatusTag!.Set(EntryBook.TagKind.Waiting, "当前可选");
        }

        foreach (var child in _inspectorStatsGrid!.GetChildren())
        {
            child.QueueFree();
        }

        if (lore.HasStats)
        {
            foreach (var (label, val) in new[]
            {
                ("力量", lore.Strength), ("魔法", lore.Magic),
                ("速度", lore.Speed),    ("心智", lore.Mind),
                ("社交", lore.Social),   ("魅力", lore.Charm)
            })
            {
                var chip = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
                chip.AddThemeStyleboxOverride("panel", new StyleBoxFlat
                {
                    BgColor = new Color("efe4d2"),
                    BorderColor = new Color("d4c1a5"),
                    BorderWidthLeft = 1,
                    BorderWidthTop = 1,
                    BorderWidthRight = 1,
                    BorderWidthBottom = 2,
                    CornerRadiusTopLeft = 10,
                    CornerRadiusTopRight = 10,
                    CornerRadiusBottomLeft = 10,
                    CornerRadiusBottomRight = 10,
                    ContentMarginLeft = 8,
                    ContentMarginRight = 8,
                    ContentMarginTop = 4,
                    ContentMarginBottom = 4
                });
                var r = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
                var k = EntryBook.MakeLabel(label, 15, EntryBook.InkSoft, EntryBook.BoldFont);
                k.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                var v = EntryBook.MakeLabel(val.ToString(), 17, EntryBook.Ink, EntryBook.TitleFont, HorizontalAlignment.Right);
                r.AddChild(k);
                r.AddChild(v);
                chip.AddChild(r);
                _inspectorStatsGrid.AddChild(chip);
            }
        }

        _inspectorSkillTitleLabel!.Text = $"专属技能 · {lore.SkillTitle}";
        _inspectorSkillDescLabel!.Text = lore.SkillDesc;
        _inspectorBioLabel!.Text = lore.Bio;
    }

    private void AnimateHoverInspector(bool show)
    {
        if (_hoverInspector == null || !GodotObject.IsInstanceValid(_hoverInspector))
        {
            return;
        }

        _inspectorTween?.Kill();
        if (CharacterRingStage.ForcedHoverIndex.HasValue)
        {
            _hoverInspector.Visible = show;
            _hoverInspector.Modulate = new Color(1f, 1f, 1f, show ? 1f : 0f);
            _rightButton.Modulate = new Color(1f, 1f, 1f, show ? 0f : 1f);
            return;
        }

        if (show)
        {
            _hoverInspector.Visible = true;
            _inspectorTween = CreateTween().SetParallel(true).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            _inspectorTween.TweenProperty(_hoverInspector, "modulate:a", 1f, 0.16f);
            _inspectorTween.TweenProperty(_rightButton, "modulate:a", 0.12f, 0.14f);
        }
        else
        {
            _inspectorTween = CreateTween().SetParallel(true).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
            _inspectorTween.TweenProperty(_hoverInspector, "modulate:a", 0f, 0.14f);
            _inspectorTween.TweenProperty(_rightButton, "modulate:a", 1f, 0.14f);
            _inspectorTween.Chain().TweenCallback(Callable.From(() =>
            {
                if (_hoverInspector != null && GodotObject.IsInstanceValid(_hoverInspector))
                {
                    _hoverInspector.Visible = false;
                }
            }));
        }
    }

    private void OnRingIntroRevealProgressChanged(float camIntro)
    {
        if (CharacterRingStage.ForcedIntroTime.HasValue)
        {
            ApplyOverlayUiAlpha(1f);
            return;
        }

        // 翻页与前大半段“书本放平”运镜期间保持画面纯净，临近落定（camIntro 0.58→0.96）时柔滑浮现选角浮签与按钮
        var alpha = PapercraftBalloonKit.SmootherStep(Math.Clamp((camIntro - 0.58f) / 0.38f, 0f, 1f));
        ApplyOverlayUiAlpha(alpha);
    }

    private void ApplyOverlayUiAlpha(float alpha)
    {
        var col = new Color(1f, 1f, 1f, alpha);
        if (_bookStageLayer != null && GodotObject.IsInstanceValid(_bookStageLayer))
        {
            _bookStageLayer.Modulate = col;
        }
        if (_rootMarginLayer != null && GodotObject.IsInstanceValid(_rootMarginLayer))
        {
            _rootMarginLayer.Modulate = col;
        }
        if (_playerBookmarkLayer != null && GodotObject.IsInstanceValid(_playerBookmarkLayer))
        {
            _playerBookmarkLayer.Modulate = col;
        }
    }

    private void SyncRingBuildOptions()
    {
        if (_ringStage == null)
        {
            return;
        }

        // 若由房间页翻页进入，等 0.8s 翻页落地后再启动“书本俯视放平到桌面”球面运镜，确保零跳切！
        var turnPlaying = GetTree().Root.FindChild("PageTurn", true, false) != null;
        var delay = turnPlaying ? PageTurn.Duration + 0.06f : 0.04f;
        _ringStage.SetOptions(_options, _currentIndex, playIntro: true, introDelay: delay);
    }

    private void SyncRingSelection(int index, bool animate)
    {
        _ringStage?.SetSelectedIndex(index, animate);
    }

    private void SyncRingOccupancy(int index, bool occupied)
    {
        _ringStage?.SetOccupied(index, occupied);
        if (_inspectedIndex == index && _hoverInspector?.Visible == true)
        {
            PopulateHoverInspector(index);
        }
    }

    private void SyncRingLockState()
    {
        if (_ringStage == null)
        {
            return;
        }

        _ringStage.SetLocked(IsCarouselLocked());
    }

    private void SyncRingConfirmMount(int index)
    {
        _ringStage?.TriggerConfirmMount(index);
    }
}
