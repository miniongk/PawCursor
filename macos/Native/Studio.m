#import "Controls.h"
#import <UniformTypeIdentifiers/UniformTypeIdentifiers.h>
#ifdef PAW_PACKS
#import <ServiceManagement/ServiceManagement.h>
#endif

#define R(x,y,w,h) NSMakeRect((x),(y),(w),(h))
#define L(text) [_model local:@text]
#define W(key) (_model.words[@key])

static NSTextField *footnote(NSView *parent, NSRect rect, NSString *text) {
    NSTextField *l=PCLabel(parent,rect,text,12,NSFontWeightRegular);
    l.textColor=NSColor.secondaryLabelColor;
    l.lineBreakMode=NSLineBreakByWordWrapping;
    l.maximumNumberOfLines=3;
    l.cell.wraps=YES;
    l.cell.scrollable=NO;
    return l;
}

static NSPopUpButton *popup(NSView *page, NSRect rect, NSString *label, NSArray<NSString *> *titles,
                            NSArray<NSNumber *> *tags, NSInteger current, id target, SEL action) {
    NSPopUpButton *menu=[[NSPopUpButton alloc] initWithFrame:rect pullsDown:NO];
    menu.tag=0;
    for (NSUInteger i=0;i<titles.count;i++) {
        [menu addItemWithTitle:titles[i]];
        menu.lastItem.tag=tags ? tags[i].integerValue : (NSInteger)i;
    }
    [menu selectItemWithTag:current];
    menu.target=target; menu.action=action; menu.accessibilityLabel=label;
    [page addSubview:menu];
    return menu;
}

// AppKit may deliver the final well action after a popup or Apply has
// already read the draft. The well itself is the authoritative last sample.
@interface PCStyleWell : NSColorWell
@property(nonatomic,copy) NSColor *sampled;
@property(nonatomic,copy) NSString *ownerKey;
@end
@implementation PCStyleWell
@end

@interface PCStudioWindow : NSWindow
@property (weak) PCStudio *owner;
@end

@implementation PCStudioWindow
- (void)keyDown:(NSEvent *)e {
    if (e.keyCode==120) { [_owner pin]; return; } // F2
    if (e.keyCode==53) { [_owner.host dismiss]; return; }
    if (e.keyCode==36 || e.keyCode==76) { [_owner.host apply:_owner.draft]; return; }
    [super keyDown:e];
}
@end

@implementation PCStudio {
    PCPage *_root, *_page;
    PCPick *_drafts[4];
    PCChoice *_audio, *_apply, *_soundCheck;
    NSTextField *_percent, *_label, *_hint, *_badge;
    NSSlider *_gain;
    NSSegmentedControl *_sizes, *_families;
    NSTimer *_pinTimer;
    NSInteger _countdown;
    NSButton *_pinButton;
    BOOL _fresh, _browse, _editing;
    __weak PCStyleWell *_recentWell;
    NSTimeInterval _recentSample;
    NSMutableDictionary<NSString *,NSArray<NSNumber *> *> *_pending;
    NSMutableDictionary<NSString *,NSMutableArray *> *_undo, *_redo;
    NSMutableDictionary<NSString *,NSNumber *> *_remembered;
#ifdef PAW_PACKS
    NSMutableDictionary<NSString *,NSString *> *_rememberedPacks;
    NSInteger _speciesPage;
    PCChoice *_updateButton;
#endif
    PCChoice *_undoButton, *_redoButton, *_resetButton;
}

- (instancetype)initWithModel:(PCModel *)model {
    if ((self=[super init])) {
        _model=model;
        PCStudioWindow *window=[[PCStudioWindow alloc] initWithContentRect:R(0,0,936,578)
            styleMask:NSWindowStyleMaskTitled|NSWindowStyleMaskClosable|NSWindowStyleMaskMiniaturizable
            backing:NSBackingStoreBuffered defer:NO];
        _window=window;
        window.owner=self;
        window.releasedWhenClosed=NO;
#ifdef PAW_PACKS
        NSString *version=PCAppVersion();
#else
        NSString *version=[NSBundle.mainBundle objectForInfoDictionaryKey:@"CFBundleShortVersionString"];
#endif
        window.title=[NSString stringWithFormat:@"PawCursor   ·   %@",version ?: @"2.7.0"];
        _remembered=[NSMutableDictionary dictionary];
#ifdef PAW_PACKS
        _rememberedPacks=[NSMutableDictionary dictionary];
#endif
        window.delegate=self;
        window.movableByWindowBackground=YES;
        window.collectionBehavior=NSWindowCollectionBehaviorMoveToActiveSpace;
        _root=[[PCPage alloc] initWithFrame:R(0,0,936,578)];
        window.contentView=_root;
        _stage=[[PCCanvas alloc] initWithFrame:R(20,20,356,287)];
        _stage.stage=YES;
        _stage.clipsToBounds=YES;
        __weak PCStudio *weak=self;
        _stage.input=^(NSInteger buttons, NSInteger scroll){ [weak.host react:buttons scroll:scroll]; };
        _fresh=YES;
    }
    return self;
}
- (void)show {
    if (!_window.visible) {
        for (NSInteger k=0;k<4;k++) _drafts[k]=[_model.slots[k] copy];
        _tab=0;
        _draft=_drafts[_model.live.kind];
        _pending=[_model.outfits mutableCopy];
        _undo=[NSMutableDictionary dictionary];
        _redo=[NSMutableDictionary dictionary];
        _browse=_draft.kind==PCCat;
        _editing=NO;
        [self rememberPreset];
        _stage.picture=nil;
        [self refresh];
        if (_fresh) { [_window center]; _fresh=NO; }
    }
    if (!NSApp.active) [NSApp activate];
    if (_window.miniaturized) [_window deminiaturize:nil];
    [_window makeKeyAndOrderFront:nil];
}
- (BOOL)windowShouldClose:(NSWindow *)window { [_host dismiss]; return NO; }
- (void)windowWillMiniaturize:(NSNotification *)n { [self cancelPin]; }
- (void)windowDidMiniaturize:(NSNotification *)n { [_host changed]; }
- (void)windowDidDeminiaturize:(NSNotification *)n { [_host changed]; }
- (void)close {
    [self closeWells];
    [self cancelPin];
    // Returning to the album closes this editing session. Removing only
    // its ordering can let a pending AppKit activation raise the editor
    // again after the album has taken focus. The retained window is reusable.
    if (_window.visible || _window.miniaturized) {
        NSWindowAnimationBehavior animation=_window.animationBehavior;
        _window.animationBehavior=NSWindowAnimationBehaviorNone;
        [_window close];
        _window.animationBehavior=animation;
    }
    [_stage clearTrail];
    _stage.picture=nil;
#ifdef PAW_PACKS
    // Only visible gallery controls retain decoded pack images.
    if (_model.catalog) _page.subviews=@[];
#endif
}
- (void)refresh {
    [self readWells];
    [self closeWells];
    [self cancelPin];
    _root.subviews=@[];
    [_root addSubview:_stage];
    _page=[[PCPage alloc] initWithFrame:R(396,0,540,578)];
    _page.paper=YES;
    [_root addSubview:_page];
    _label=PCLabel(_root,R(24,321,230,28),@"",19,NSFontWeightSemibold);
    _badge=PCLabel(_root,R(249,326,124,20),@"",12,NSFontWeightMedium);
    _badge.alignment=NSTextAlignmentRight;
    _badge.textColor=NSColor.secondaryLabelColor;
    _hint=footnote(_root,R(24,355,352,38),@"");
    PCLine(_root,23,397,350);
    PCLabel(_root,R(24,418,125,20),W("size"),13,NSFontWeightMedium);
    _sizes=[NSSegmentedControl segmentedControlWithLabels:W("sizes") trackingMode:NSSegmentSwitchTrackingSelectOne
        target:self action:@selector(sizeChanged:)];
    _sizes.frame=R(145,410,232,32);
    _sizes.segmentStyle=NSSegmentStyleRounded;
    _sizes.accessibilityLabel=W("size");
    [_root addSubview:_sizes];
    _audio=PCButton(_root,R(18,453,33,34),@"",PCIcon,self,@selector(mute:),0);
    _audio.toolTip=W("mute"); _audio.accessibilityLabel=W("mute");
    PCLabel(_root,R(55,462,115,22),W("audio"),12,NSFontWeightMedium);
    _gain=[NSSlider sliderWithValue:0 minValue:0 maxValue:100 target:self action:@selector(gain:)];
    _gain.frame=R(165,457,159,24);
    _gain.trackFillColor=PCOrange();
    _gain.continuous=YES;
    _gain.accessibilityLabel=W("audio");
    _gain.toolTip=W("volumeTip");
    [_root addSubview:_gain];
    _percent=PCLabel(_root,R(323,462,50,24),@"",12,NSFontWeightRegular);
    _percent.font=[NSFont monospacedDigitSystemFontOfSize:12 weight:NSFontWeightMedium];
    _percent.alignment=NSTextAlignmentRight;
    _apply=PCButton(_root,R(19,508,358,51),W("select"),PCPrimary,self,@selector(apply:),0);
    _apply.art=PCSymbol(@"desktopcomputer",17);
    _apply.keyEquivalent=@"\r";
    [self updateDraft];
    [self refreshPage];
}
- (void)updateVolume {
    NSInteger setting=_model.levels[_draft.kind].integerValue;
    NSInteger gain=[_model gain:_draft.kind];
    _gain.integerValue=setting;
    _percent.stringValue=[NSString stringWithFormat:@"%ld%%",(long)setting];
    _percent.textColor=_model.muted ? NSColor.tertiaryLabelColor : NSColor.secondaryLabelColor;
    _audio.art=PCSymbol(!gain ? @"speaker.slash.fill" : (gain>55 ? @"speaker.wave.3.fill":@"speaker.wave.2.fill"),16);
    _audio.picked=_model.muted;
    _soundCheck.enabled=gain>0;
    _soundCheck.toolTip=gain ? W("testSound") : (_model.muted ? W("mutedAll") : W("silentGroup"));
}
- (void)updateDraft {
    _label.stringValue=[_model name:_draft];
    _label.toolTip=_label.stringValue;
    _stage.kind=_draft.kind;
    _stage.accessibilityLabel=W("preview");
    BOOL live=[_model.live.values isEqual:_draft.values] && [_pending isEqual:_model.outfits];
    _badge.stringValue=_model.paused ? W("paused") : (live ? W("live") : W("preview"));
    if (_draft.kind==PCCat && _draft.index>13)
        _hint.stringValue=L("点一下试试它的反应，或去「动作」听听它的声音。|點一下試試牠的反應，或到「動作」聽聽牠的聲音。|Click to interact or open Actions to hear this companion.|クリックで遊んだり、アクションで声を聞いたりできます。|클릭해서 놀거나 동작 탭에서 친구의 소리를 들어 보세요.");
    else if (_draft.kind==PCCat) _hint.stringValue=W("catTip");
    else if (_draft.kind==PCDuo) _hint.stringValue=W("duoTip");
    else if (_draft.group) _hint.stringValue=L("按住 ⌥ 点按，五球就会朝着指针的方向接力跳。|按住 ⌥ 點按，五球就會朝著游標接力跳。|Option-click for a wave toward the pointer.|⌥ ＋クリックでポインタに向かってウェーブ。|⌥ 클릭으로 포인터 방향을 따라 파도타기.");
    else _hint.stringValue=L("点一下跳起来，右键比心，按住 ⌥ 点按一起应援。|點一下跳起來，右鍵比心，按住 ⌥ 點按一起應援。|Click to hop, right-click for hearts, Option-click to cheer.|クリックでジャンプ、右でハート、⌥ で応援。|클릭으로 점프, 우클릭으로 하트, ⌥ 클릭으로 응원.");
    _sizes.selectedSegment=_draft.size;
    [self updateVolume];
}
- (void)family:(NSInteger)kind {
    if (kind<0 || kind>3) return;
    [self readWells];
    _draft=_drafts[kind];
    _editing=NO;
    _browse=kind==PCCat;
    _stage.picture=nil;
    [_stage clearTrail];
    [self updateDraft]; [self refreshPage];
}
- (void)page:(NSInteger)tab { [self readWells]; _tab=tab; _editing=NO; [self refreshPage]; }
- (void)look:(NSInteger)index {
    if (index<0 || index>=(NSInteger)[_model names:_draft.kind].count) return;
    [self readWells];
#ifdef PAW_PACKS
    [_model choose:index forPick:_draft];
#else
    _draft.index=index;
#endif
    _browse=NO;
    if (_draft.group) _editing=NO;
    [self rememberPreset];
    [self updateDraft]; [self refreshPage];
}
- (void)sizeChanged:(NSSegmentedControl *)s { _draft.size=s.selectedSegment; [self updateDraft]; }
- (void)gain:(NSSlider *)s {
    _model.levels[_draft.kind]=@(s.integerValue);
    [self updateVolume]; [_host changed];
}
- (void)mute:(id)sender { [self readWells]; _model.muted=!_model.muted; [self updateVolume]; [self refreshPage]; [_host changed]; }
- (void)apply:(id)sender { [_host apply:_draft]; }
- (void)selectFamily:(NSSegmentedControl *)s { [self family:s.selectedSegment]; }
- (void)switchTab:(NSButton *)b { [self page:b.tag]; }
- (void)pick:(NSButton *)b { [self look:b.tag]; }
- (void)shuffle:(id)sender {
    if (_draft.kind==PCCat && _browse) {
        uint32_t count=(uint32_t)[_model names:PCCat].count;
        if (count>1) [self look:(_draft.index+arc4random_uniform(count-1)+1)%count];
        return;
    }
    NSArray<NSNumber *> *ids=[self presets];
    uint32_t count=(uint32_t)ids.count;
    if (count>1) {
        NSUInteger i=[ids indexOfObject:@(_draft.index)];
        [self look:ids[(i+arc4random_uniform(count-1)+1)%count].integerValue];
    }
}
- (void)play:(NSButton *)b { [_host playAction:b.tag]; }
- (void)refreshPage {
    [self closeWells];
    [self cancelPin];
    _page.subviews=@[];
    _soundCheck=nil;
    NSArray *icons=@[@"pawprint.fill",@"sparkles",@"cursorarrow",@"gearshape"];
    for (NSInteger t=0;t<4;t++) {
        PCChoice *b=PCButton(_page,R(20+t*126,17,122,40),W("tabs")[t],PCNavigation,self,@selector(switchTab:),t);
        b.art=PCSymbol(icons[t],15);
        b.picked=t==_tab;
    }
    PCLine(_page,22,69,496);
    if (_tab<2) {
        _families=[NSSegmentedControl segmentedControlWithLabels:W("family")
            trackingMode:NSSegmentSwitchTrackingSelectOne target:self action:@selector(selectFamily:)];
        _families.frame=R(19,84,502,36);
        _families.segmentStyle=NSSegmentStyleRounded;
        _families.controlSize=NSControlSizeLarge;
        _families.selectedSegment=_draft.kind;
        _families.accessibilityLabel=W("tabs")[0];
        [_page addSubview:_families];
    }
    switch (_tab) {
        case 0: [self gallery]; break;
        case 1: [self actions]; break;
        case 2: [self toys]; break;
        case 3: [self preferences]; break;
    }
}
// Read before changing _draft or _editing. Flushing unconditionally from
// closeWells would also reapply a discarded colour on Cancel or Reset.
- (void)readWells {
    if (!_editing || _tab!=0) return;
    for (NSView *v in _page.subviews) if ([v isKindOfClass:PCStyleWell.class]) {
        PCStyleWell *well=(PCStyleWell *)v;
        if (![well.color isEqual:well.sampled]) [self paint:well];
    }
}
- (NSDictionary *)draftOutfits { [self readWells]; return _pending; }
- (NSArray<NSNumber *> *)previewAppearance {
    [self readWells];
    return self.appearance;
}
- (NSArray<NSNumber *> *)appearance {
    return _pending[_draft.styleKey] ?: [_model style:_draft][@"look"];
}
- (NSDictionary *)groupFor:(NSInteger)index {
    for (NSDictionary *group in _model.data[@"groups"])
        for (NSDictionary *line in group[@"lines"])
            if ([line[@"ids"] containsObject:@(index)]) return group;
    return nil;
}
- (NSDictionary *)selectedLine {
    NSDictionary *group=[self groupFor:_draft.index];
    for (NSDictionary *line in group[@"lines"])
        if ([line[@"ids"] containsObject:@(_draft.index)]) return line;
    return nil;
}
#ifdef PAW_PACKS
- (BOOL)catalogBusy {
    if (!_window.visible && !_window.miniaturized) return NO;
    if (_window.attachedSheet || _countdown || ![_pending isEqual:_model.outfits]) return YES;
    if (_editing) for (NSView *v in _page.subviews)
        if ([v isKindOfClass:NSColorWell.class] && [(NSColorWell *)v isActive]) return YES;
    return NO;
}
- (void)catalogChanged {
    if (!_window.visible && !_window.miniaturized) return;
    [_model resolve:_drafts[PCCat]];
    _pending=[_model.outfits mutableCopy];
    // The undo/redo dictionaries are already keyed by stable style addresses.
    if (_draft.kind==PCCat) {
        if (_draft.packKey && !_draft.index) { _browse=YES; _editing=NO; _speciesPage=0; }
        else [self rememberPreset];
    }
    _stage.picture=nil;
    [self updateDraft];
    [self refreshPage];
}
- (BOOL)previewPack:(NSString *)key {
    PCPick *preview=[_model.catalog previewForKey:key];
    if (!preview || !_window.visible || self.catalogBusy) return NO;
    _tab=0;
    _draft=_drafts[preview.kind];
    _editing=NO;
    _stage.picture=nil;
    [_stage clearTrail];
    [self look:preview.index];
    return YES;
}
- (void)rememberAt:(NSString *)address {
    if (_draft.packKey && _draft.index>=PCFirstPack) {
        _rememberedPacks[address]=_draft.packKey;
        [_remembered removeObjectForKey:address];
    } else {
        [_rememberedPacks removeObjectForKey:address];
        _remembered[address]=@(_draft.index);
    }
}
- (void)pageControls:(NSInteger)page total:(NSInteger)total x:(CGFloat)x y:(CGFloat)y action:(SEL)sel {
    PCChoice *back=PCButton(_page,R(x,y,31,31),@"",PCQuiet,self,sel,-1);
    back.art=PCSymbol(@"chevron.left",14);
    back.accessibilityLabel=L("上一页|上一頁|Previous page|前のページ|이전 페이지");
    NSString *label=[NSString stringWithFormat:@"%ld / %ld",(long)page+1,(long)total];
    PCLabel(_page,R(x+33,y+7,56,20),label,12,NSFontWeightMedium).alignment=NSTextAlignmentCenter;
    PCChoice *next=PCButton(_page,R(x+91,y,31,31),@"",PCQuiet,self,sel,1);
    next.art=PCSymbol(@"chevron.right",14);
    next.accessibilityLabel=L("下一页|下一頁|Next page|次のページ|다음 페이지");
}
- (void)turnSpecies:(NSButton *)button {
    NSInteger total=([_model.data[@"groups"] count]+15)/16;
    if (total<2) return;
    _speciesPage=(_speciesPage+button.tag+total)%total;
    [self refreshPage];
}
- (void)turnPresets:(NSButton *)button {
    NSArray<NSNumber *> *all=self.presets;
    NSInteger total=(all.count+14)/15;
    if (total<2) return;
    NSInteger page=[all indexOfObject:@(_draft.index)]/15;
    NSInteger first=((page+button.tag+total)%total)*15;
    [self look:all[first].integerValue];
}
#endif
- (NSNumber *)rememberedAt:(NSString *)address {
#ifdef PAW_PACKS
    NSString *key=_rememberedPacks[address];
    if (key) return _model.catalog.ids[key];
#endif
    return _remembered[address];
}
- (void)rememberPreset {
    if (_draft.kind!=PCCat) return;
    NSDictionary *group=[self groupFor:_draft.index];
    NSNumber *first=[[self selectedLine][@"ids"] firstObject];
    if (group && first) {
#ifdef PAW_PACKS
        _speciesPage=[_model.data[@"groups"] indexOfObject:group]/16;
        [self rememberAt:group[@"key"]];
        if ([group[@"lines"] count]>1) [self rememberAt:first.stringValue];
#else
        _remembered[group[@"key"]]=@(_draft.index);
        _remembered[first.stringValue]=@(_draft.index);
#endif
    }
}
- (void)openGroup:(NSButton *)sender {
    NSDictionary *group=_model.data[@"groups"][sender.tag];
    NSNumber *index=[self rememberedAt:group[@"key"]] ?: group[@"lines"][0][@"ids"][0];
    [self look:index.integerValue];
}
- (void)changeLine:(NSPopUpButton *)sender {
    NSNumber *first=@(sender.selectedItem.tag);
    [self look:([self rememberedAt:first.stringValue] ?: first).integerValue];
}
- (void)showSpecies:(id)sender { [self readWells]; _browse=YES; _editing=NO; [self refreshPage]; }
- (void)showPresets:(id)sender { [self readWells]; _browse=NO; _editing=NO; [self refreshPage]; }
- (void)editAppearance:(id)sender {
    if (![_model style:_draft]) return;
    _editing=YES;
    _browse=NO;
    [self refreshPage];
}
- (void)species {
    NSArray *groups=_model.data[@"groups"];
    NSDictionary *current=[self groupFor:_draft.index];
    NSString *title=L("选择种类|選擇種類|Choose a species|種類を選ぶ|종류 선택");
    NSInteger first=0, count=groups.count;
    CGFloat titleWidth=240;
#ifdef PAW_PACKS
    if (count>16) {
        NSInteger pages=(count+15)/16;
        _speciesPage=MIN(_speciesPage,pages-1);
        first=_speciesPage*16;
        count=MIN(16,count-first);
        titleWidth=154;
        [self pageControls:_speciesPage total:pages x:187 y:127 action:@selector(turnSpecies:)];
    }
#endif
    PCLabel(_page,R(24,133,titleWidth,24),title,14,NSFontWeightSemibold);
    PCChoice *go=PCButton(_page,R(320,125,199,34),L("当前搭配|目前搭配|Current look|今の組み合わせ|현재 꾸미기"),PCQuiet,self,@selector(showPresets:),0);
    go.art=PCSymbol(@"slider.horizontal.3",15);
    PCPick *sample=[_draft copy];
    NSInteger rows=MAX(1,((NSInteger)groups.count+3)/4);
#ifdef PAW_PACKS
    rows=MIN(4,rows);
#endif
    CGFloat dy=340./rows;
    for (NSInteger i=0;i<count;i++) {
        NSDictionary *group=groups[first+i];
        NSNumber *index=[self rememberedAt:group[@"key"]] ?: group[@"lines"][0][@"ids"][0];
        sample.index=index.integerValue;
        PCChoice *b=PCButton(_page,R(21+(i%4)*126,163+(i/4)*dy,120,dy-5),
            [_model titleForGroup:group],PCGallery,self,@selector(openGroup:),first+i);
        b.picked=[group isEqual:current];
        b.art=[_model thumb:sample]; b.toolTip=b.title;
    }
}
- (NSArray<NSNumber *> *)presets {
    if (_draft.kind==PCCat) return [self selectedLine][@"ids"];
    NSMutableArray *indexes=[NSMutableArray array];
    for (NSInteger i=0;i<(NSInteger)[_model names:_draft.kind].count;i++) [indexes addObject:@(i)];
    return indexes;
}
- (void)presetsPage {
    NSArray<NSNumber *> *ids=[self presets];
    BOOL animal=_draft.kind==PCCat;
    if (animal) {
        NSDictionary *group=[self groupFor:_draft.index];
        PCChoice *back=PCButton(_page,R(20,126,146,34),[_model titleForGroup:group],
            PCQuiet,self,@selector(showSpecies:),0);
        back.art=PCSymbol(@"chevron.left",13);
        back.toolTip=L("查看所有种类|查看所有種類|All species|すべての種類|모든 종류");
        NSArray *lines=group[@"lines"];
        if (lines.count>1) {
            NSMutableArray *titles=[NSMutableArray array], *indexes=[NSMutableArray array];
            for (NSDictionary *line in lines) {
                [titles addObject:[_model titleForGroup:line]];
                [indexes addObject:line[@"ids"][0]];
            }
            NSString *label=L("品种|品種|Variety|品種|품종");
            popup(_page,R(172,128,194,30),label,titles,indexes,ids.firstObject.integerValue,self,@selector(changeLine:));
        }
    } else {
        PCLabel(_page,R(24,134,320,24),W("family")[_draft.kind],14,NSFontWeightSemibold);
    }
    if ([_model style:_draft]) {
        PCChoice *style=PCButton(_page,R(371,126,148,34),L("花色与配件|花色與配件|Customize|着せ替え|꾸미기"),
            PCQuiet,self,@selector(editAppearance:),0);
        style.art=PCSymbol(@"paintpalette",16);
        style.picked=_pending[_draft.styleKey]!=nil;
    } else if (_draft.group) {
        PCLabel(_page,R(190,133,325,22),L("可在单球中分别搭配|可在單球中分別搭配|Style the five balls individually|各ボールで着せ替え|각 공을 따로 꾸며 보세요"),12,NSFontWeightMedium);
    }
    CGFloat available=340.;
#ifdef PAW_PACKS
    if (animal && ids.count>15) {
        NSUInteger page=[ids indexOfObject:@(_draft.index)]/15;
        [self pageControls:page total:(ids.count+14)/15 x:208 y:471 action:@selector(turnPresets:)];
        ids=[ids subarrayWithRange:NSMakeRange(page*15,MIN(15,ids.count-page*15))];
        available=302.;
    }
#endif
    NSInteger count=ids.count;
    NSInteger cols=_draft.kind==PCBubu ? 6 : (count>15 ? 4 : count>8 ? 5 : count>4 ? 4 : 3);
    NSInteger rows=MAX(1,(count+cols-1)/cols);
    CGFloat step=504./cols, dy=MIN(164.,available/rows);
    NSArray *names=[_model names:_draft.kind];
    PCPick *sample=[_draft copy];
    for (NSInteger i=0;i<count;i++) {
        NSInteger idx=ids[i].integerValue;
#ifdef PAW_PACKS
        [_model choose:idx forPick:sample];
#else
        sample.index=idx;
#endif
        NSString *title=names[idx];
        if (animal && [title containsString:@"·"]) title=[title componentsSeparatedByString:@"·"].lastObject;
        PCChoice *b=PCButton(_page,R(21+(i%cols)*step,164+(i/cols)*dy,step-6,dy-6),
            title,PCGallery,self,@selector(pick:),idx);
        b.art=[_model thumb:sample]; b.picked=idx==_draft.index;
        b.styled=_pending[sample.styleKey]!=nil;
        b.toolTip=names[idx]; b.accessibilityLabel=names[idx];
    }
    if (rows==1) {
        footnote(_page,R(24,359,484,42),L("每一款的花色和配件会分别保存。点左侧的伙伴，看看它会怎么回应。|每一款的花色和配件會分別儲存。點左側的夥伴，看看牠會怎麼回應。|Each preset keeps its own colors and accessories. Click your companion to try an interaction.|色やアクセサリーは個別に保存されます。左の仲間をクリックしてみましょう。|색상과 액세서리는 각각 저장돼요. 왼쪽의 친구를 클릭해 보세요."));
    }
}
// The visible preview, undo stacks and palette are a single draft session.
// Only PCApp's Apply action transfers these immutable rows into PCModel.
- (void)closeWells {
    for (NSView *v in _page.subviews) if ([v isKindOfClass:NSColorWell.class]) {
        NSColorWell *well=(NSColorWell *)v;
        well.target=nil; well.action=NULL;
        if ([well isActive]) {
            [well deactivate];
            [NSColorPanel.sharedColorPanel orderOut:nil];
        }
    }
}
- (void)updateHistory {
    NSString *key=_draft.styleKey;
    _undoButton.enabled=_undo[key].count>0;
    _redoButton.enabled=_redo[key].count>0;
    _resetButton.enabled=_pending[key]!=nil;
}
- (void)pushLook:(NSArray *)look to:(NSMutableDictionary<NSString *,NSMutableArray *> *)history {
    NSString *key=_draft.styleKey;
#ifdef PAW_PACKS
    // A default is a reference, not a snapshot of a particular revision.
    if (!_draft.packKey && !_pending[key]) look=@[];
#endif
    if (!history[key]) history[key]=[NSMutableArray array];
    NSMutableArray *stack=history[key];
    if (stack.count>=64) [stack removeObjectAtIndex:0];
    [stack addObject:look];
}
- (void)previewLook:(NSArray *)look refresh:(BOOL)refresh {
    NSString *key=_draft.styleKey;
    if ([look isEqual:[_model style:_draft][@"look"]]) [_pending removeObjectForKey:key];
    else _pending[key]=[look copy];
    [self updateDraft];
    if (refresh) [self refreshPage];
    else [self updateHistory];
}
- (void)revise:(NSArray *)look refresh:(BOOL)refresh {
    NSArray *before=self.appearance;
    BOOL same=[before isEqual:look];
#ifdef PAW_PACKS
    if (same && !_draft.packKey && _pending[_draft.styleKey] &&
        look==[_model style:_draft][@"look"]) same=NO;
#endif
    if (!before || same) return;
    [self pushLook:before to:_undo];
    [_redo removeObjectForKey:_draft.styleKey];
    [self previewLook:look refresh:refresh];
}
- (void)history:(NSButton *)sender {
    [self readWells];
    BOOL undo=sender.tag==0;
    NSMutableArray *from=(undo ? _undo : _redo)[_draft.styleKey];
    NSArray *look=from.lastObject;
    if (!look) return;
    [self pushLook:self.appearance to:undo ? _redo : _undo];
    [from removeLastObject];
#ifdef PAW_PACKS
    if (!_draft.packKey) {
        if (look.count) _pending[_draft.styleKey]=look;
        else [_pending removeObjectForKey:_draft.styleKey];
        [self updateDraft]; [self refreshPage];
        return;
    }
#endif
    [self previewLook:look refresh:YES];
}
- (void)resetLook:(id)sender { [self readWells]; [self revise:[_model style:_draft][@"look"] refresh:YES]; }
- (void)resetPart:(NSButton *)sender {
    [self readWells];
    NSMutableArray *v=[self.appearance mutableCopy];
    NSInteger i=4+sender.tag-500;
    v[i]=[_model style:_draft][@"look"][i];
    [self revise:v refresh:YES];
}
- (void)wear:(NSPopUpButton *)sender {
    [self readWells];
    NSMutableArray *v=[self.appearance mutableCopy];
    v[sender.tag]=@(sender.selectedItem.tag);
    [self revise:v refresh:YES];
}
- (void)hair:(NSSegmentedControl *)sender {
    [self readWells];
    NSMutableArray *v=[self.appearance mutableCopy];
    v[1]=@(sender.selectedSegment);
    [self revise:v refresh:YES];
}
- (void)paint:(PCStyleWell *)sender {
    if (!_editing || sender.superview!=_page || ![sender.ownerKey isEqual:_draft.styleKey] ||
        sender.tag<0 || sender.tag>8) return;
    NSColor *rgb=[sender.color colorUsingColorSpace:NSColorSpace.sRGBColorSpace];
    if (!rgb) return;
    uint32_t value=0;
    for (NSNumber *component in @[@(rgb.redComponent),@(rgb.greenComponent),@(rgb.blueComponent)]) {
        value=(value<<8)|(uint32_t)lround(fmin(1,fmax(0,component.doubleValue))*255);
    }
    value|=0xff000000u;
    sender.sampled=sender.color;
    if (value==[self displayColor:sender.tag]) return;
    NSMutableArray *v=[self.appearance mutableCopy];
    v[sender.tag+4]=@((int32_t)value);
    // Treat a continuous drag as one edit, not dozens of undo steps.
    NSTimeInterval now=NSProcessInfo.processInfo.systemUptime;
    if (_recentWell==sender && now-_recentSample<.45) [self previewLook:v refresh:NO];
    else [self revise:v refresh:NO];
    _recentSample=now; _recentWell=sender;
    [self updatePart:sender.tag];
}
- (uint32_t)displayColor:(NSInteger)part {
    NSArray<NSNumber *> *v=self.appearance;
    if (v[4+part].intValue) return (uint32_t)v[4+part].intValue;
    NSDictionary *style=[_model style:_draft];
    NSArray *palette=style[@"patternPalettes"][[v[0] stringValue]];
    if (palette.count==9 && (part==0 || part==2 || part==8)) return [palette[part] unsignedIntValue];
    if (part==6) return v[2].integerValue==1 ? 0xff79ac56u : 0xffd85752u;
    if (part==8 && !_draft.figure) {
        switch (v[0].integerValue) {
            case 13: case 15: return 0xfffff9e8u;
            case 16: return 0xffb21e4au;
            case 10: return 0xfff49996u;
            case 6: case 12: return 0xffffeed9u;
            case 8: return 0xff6b443du;
        }
    }
    return (uint32_t)[[_model style:_draft][@"palette"][part] intValue];
}
- (void)updatePart:(NSInteger)part {
    NSTextField *label=(NSTextField *)[_page viewWithTag:400+part];
    label.stringValue=[NSString stringWithFormat:@"#%06X",(unsigned)([self displayColor:part]&0xffffff)];
    PCChoice *reset=(PCChoice *)[_page viewWithTag:500+part];
    reset.enabled=![self.appearance[4+part] isEqual:[_model style:_draft][@"look"][4+part]];
}
- (NSString *)partLabel:(NSInteger)part {
    if (part==8) return _draft.figure ? L("贴花|貼花|Print|ステッカー|스티커") :
        W("prints")[self.appearance[0].integerValue];
    NSString *group=_draft.figure ? @"" : [self groupFor:_draft.index][@"key"];
    if ([group isEqual:@"birds"]) {
        if (part==2) return L("脸颊|臉頰|Cheeks|ほっぺ|볼");
        if (part==4) return L("嘴和脚|嘴和腳|Beak / feet|くちばし・足|부리와 발");
        if (part==5) return L("翅膀|翅膀|Wings|翼|날개");
    }
    if ([group isEqual:@"mustelid"] && part==2) return L("面罩背毛|面罩背毛|Mask / back|顔・背中|얼굴과 등");
    if ([group isEqual:@"hamster"] && part==5) return L("耳内和尾|耳內和尾|Ears / tail|耳・しっぽ|귀와 꼬리");
    if ([group isEqual:@"insects"]) {
        if (part==1) return L("翅面|翅面|Wings|羽|날개");
        if (part==5) return L("触角|觸角|Antennae|触角|더듬이");
    }
    if ([group isEqual:@"snake"] && part==4) return L("舌尖|舌尖|Tongue|舌|혀");
    if ([group isEqual:@"frog"] && part==5) return L("颊斑|頰斑|Cheeks|ほっぺ|볼");
    if ([group isEqual:@"milkfrog"]) {
        if (part==2) return L("明暗与装饰|明暗與裝飾|Detail|ディテール|디테일");
        if (part==4) return L("手掌|手掌|Hands|手|손");
        if (part==5) return L("脚掌|腳掌|Feet|足|발");
    }
    if ([group isEqual:@"cat"] && (_draft.index==0 || _draft.index==9) && part==2)
        return L("耳内|耳內|Inner ear|耳の内側|귀 안쪽");
    return @[L("主色|主色|Base|基本色|기본색"),L("胸腹|胸腹|Chest|おなか|가슴"),
        L("花纹|花紋|Markings|模様|무늬"),L("眼睛|眼睛|Eyes|目|눈"),
        L("脚爪|腳爪|Paws|足|발"),L("尾巴|尾巴|Tail|しっぽ|꼬리"),
        L("头饰|頭飾|Hat|帽子|모자"),L("颈饰|頸飾|Collar|首飾り|목 장식")][part];
}
- (void)editor {
    NSDictionary *style=[_model style:_draft];
    NSArray<NSNumber *> *v=self.appearance;
    PCChoice *back=PCButton(_page,R(20,126,153,34),L("预设|預設|Presets|プリセット|프리셋"),PCQuiet,self,@selector(showPresets:),0);
    back.art=PCSymbol(@"chevron.left",14);
    _undoButton=PCButton(_page,R(223,126,79,34),L("撤销|復原|Undo|戻す|취소"),PCQuiet,self,@selector(history:),0);
    _undoButton.art=PCSymbol(@"arrow.uturn.backward",14);
    _redoButton=PCButton(_page,R(306,126,79,34),L("重做|重做|Redo|やり直す|다시"),PCQuiet,self,@selector(history:),1);
    _redoButton.art=PCSymbol(@"arrow.uturn.forward",14);
    _resetButton=PCButton(_page,R(389,126,130,34),L("还原这款|還原這款|Reset preset|初期設定|초기화"),PCQuiet,self,@selector(resetLook:),0);
    [self updateHistory];
    NSArray *tags=style[@"patterns"];
    NSMutableArray *patterns=[NSMutableArray array];
    for (NSNumber *n in tags) [patterns addObject:W("prints")[n.integerValue]];
    NSString *pattern=L("图案|圖案|Pattern|模様|무늬");
    PCLabel(_page,R(24,179,70,22),pattern,13,NSFontWeightMedium);
    popup(_page,R(96,173,167,31),pattern,patterns,tags,v[0].integerValue,self,@selector(wear:)).tag=0;
    if ([style[@"hair"] boolValue]) {
        NSSegmentedControl *hair=[NSSegmentedControl segmentedControlWithLabels:
            @[L("短毛|短毛|Short hair|短毛|단모"),L("长毛|長毛|Long hair|長毛|장모")]
            trackingMode:NSSegmentSwitchTrackingSelectOne target:self action:@selector(hair:)];
        hair.tag=0; hair.frame=R(279,173,240,31);
        hair.selectedSegment=v[1].integerValue;
        hair.accessibilityLabel=L("毛长|毛長|Coat length|毛の長さ|털 길이");
        [_page addSubview:hair];
    }
    NSString *hat=[self partLabel:6], *collar=[self partLabel:7];
    NSString *none=L("不戴|不戴|None|なし|없음");
    NSArray *hats=@[none,L("小绿芽|小綠芽|Sprout|若葉|새싹"),L("贝雷帽|貝雷帽|Beret|ベレー帽|베레모"),
        L("毛线帽|毛線帽|Beanie|ニット帽|비니"),L("蝴蝶结|蝴蝶結|Ribbon|リボン|리본")];
    NSArray *collars=@[none,L("围巾|圍巾|Scarf|マフラー|목도리"),L("铃铛|鈴鐺|Bell|鈴|방울"),
        L("领结|領結|Bow tie|蝶ネクタイ|나비넥타이"),L("三角巾|三角巾|Bandana|バンダナ|반다나")];
    PCLabel(_page,R(24,220,70,22),hat,13,NSFontWeightMedium);
    popup(_page,R(96,214,167,31),hat,hats,nil,v[2].integerValue,self,@selector(wear:)).tag=2;
    PCLabel(_page,R(280,220,74,22),collar,13,NSFontWeightMedium);
    popup(_page,R(353,214,167,31),collar,collars,nil,v[3].integerValue,self,@selector(wear:)).tag=3;
    PCLine(_page,22,255,496);
    NSInteger n=0;
    for (NSNumber *part in style[@"parts"]) {
        NSInteger k=part.integerValue;
        if ((k==6 && !v[2].intValue) || (k==7 && !v[3].intValue) || (k==8 && !v[0].intValue)) continue;
        CGFloat x=23+168*(n%3), y=265+57*(n/3);
        uint32_t c=[self displayColor:k];
        PCStyleWell *well=[[PCStyleWell alloc] initWithFrame:R(x,y+4,42,35)];
        well.color=[NSColor colorWithSRGBRed:((c>>16)&255)/255. green:((c>>8)&255)/255. blue:(c&255)/255. alpha:1];
        well.tag=k; well.continuous=YES; well.sampled=well.color; well.ownerKey=_draft.styleKey;
        well.target=self; well.action=@selector(paint:);
        NSString *name=[self partLabel:k];
        well.toolTip=name; well.accessibilityLabel=name;
        [_page addSubview:well];
        PCLabel(_page,R(x+47,y+3,80,18),name,12,NSFontWeightMedium).toolTip=name;
        NSTextField *hex=PCLabel(_page,R(x+47,y+21,78,18),@"",11,NSFontWeightRegular);
        hex.font=[NSFont monospacedSystemFontOfSize:11 weight:NSFontWeightRegular];
        hex.textColor=NSColor.secondaryLabelColor;
        hex.tag=400+k;
        PCChoice *reset=PCButton(_page,R(x+126,y+6,29,30),@"",PCIcon,self,@selector(resetPart:),500+k);
        reset.art=PCSymbol(@"arrow.counterclockwise",12);
        reset.toolTip=[NSString stringWithFormat:@"%@ · %@",L("还原|還原|Reset|戻す|초기화"),name];
        reset.accessibilityLabel=reset.toolTip;
        [self updatePart:k];
        n++;
    }
    footnote(_page,R(24,447,489,46),L("点色块选颜色。点「换到桌面」保存所有搭配，关闭窗口则放弃本次试搭。|點色塊選顏色。點「換到桌面」儲存所有搭配，關閉視窗則放棄本次試搭。|Click a swatch to change its color. Use on desktop saves all your looks. Close the window to discard this session’s changes.|色をクリックして変更。デスクトップに適用すると全ての変更が保存されます。閉じると変更は破棄されます。|색을 클릭해 바꾸세요. 바탕 화면에 적용하면 모두 저장되고 창을 닫으면 변경 사항이 취소됩니다."));
}
- (void)gallery {
    if (_editing) [self editor];
    else if (_draft.kind==PCCat && _browse) [self species];
    else if (_draft.kind==PCDuo) {
        NSImageView *art=[NSImageView imageViewWithImage:[_model thumb:_draft]];
        art.frame=R(169,150,202,139);
        art.imageScaling=NSImageScaleProportionallyUpOrDown;
        [_page addSubview:art];
        NSTextField *title=PCLabel(_page,R(22,295,496,33),[_model name:_draft],22,NSFontWeightSemibold);
        title.alignment=NSTextAlignmentCenter;
        NSTextField *details=footnote(_page,R(55,341,430,60),L("卜卜在前面跳，小猫在后面追。\n试试突然折返，看看谁会从谁的头顶跳过去。|卜卜在前面跳，小貓在後面追。\n試試突然折返，看看誰會從誰的頭頂跳過去。|Bubu leads, Siamese follows.\nChange direction for a little game of leapfrog.|ブブが跳ねて、ネコが追いかける。\n急に折り返してみよう。|앞서 뛰는 부부, 뒤따르는 고양이.\n갑자기 방향을 바꿔 보세요."));
        details.alignment=NSTextAlignmentCenter;
        for (NSInteger i=0;i<2;i++) {
            PCChoice *b=PCButton(_page,R(65+i*209,416,201,48),W("figMove")[8+i],PCAction,self,@selector(play:),9+i);
            b.art=PCSymbol(i ? @"moon.stars" : @"figure.run",17);
        }
    } else {
        [self presetsPage];
    }
    PCLine(_page,22,507,496);
    PCChoice *shortcut=PCButton(_page,R(20,519,132,39),_draft.kind==PCDuo ? W("tabs")[1] : W("random"),
        PCQuiet,self,_draft.kind==PCDuo ? @selector(switchTab:) : @selector(shuffle:),_draft.kind==PCDuo ? 1 : 0);
    shortcut.art=PCSymbol(_draft.kind==PCDuo ? @"sparkles" : @"shuffle",15);
    if (_draft.kind==PCCat && !_browse && self.presets.count<=1) shortcut.enabled=NO;
    PCLabel(_page,R(164,528,81,24),W("mode"),12,NSFontWeightMedium);
    NSPopUpButton *placement=[[NSPopUpButton alloc] initWithFrame:R(237,524,147,30) pullsDown:NO];
    // Keep storage indices 1...5 for existing corner and custom pins.
    for (NSNumber *mode in @[@0,@6,@7,@1,@2,@3,@4,@5]) {
        [placement addItemWithTitle:W("places")[mode.integerValue]];
        placement.lastItem.tag=mode.integerValue;
    }
    [placement selectItemWithTag:_draft.place];
    placement.target=self;placement.action=@selector(placement:);
    placement.accessibilityLabel=W("mode");
    placement.toolTip=_draft.fixed ? W("parkTip") : _draft.place==PCClassicFollow ? W("classicTip") : _draft.place==PCPlayful ? W("playTip") : W("smartTip");
    [_page addSubview:placement];
    _pinButton=PCButton(_page,R(391,520,128,38),L("3 秒后取点|3 秒後取點|Pin in 3s|3 秒後に固定|3초 후 고정"),PCQuiet,self,@selector(startPin:),0);
    _pinButton.toolTip=L("也可以移到目标位置后按 F2|也可以移到目標位置後按 F2|Or move to the spot and press F2|ポインタを移動して F2|위치를 정하고 F2");
}
- (void)cancelPin {
    [_pinTimer invalidate]; _pinTimer=nil;
    if (_countdown) _window.alphaValue=1;
    _countdown=0;
}
- (void)placement:(NSPopUpButton *)s {
    if (s.selectedItem.tag==PCCustom) { [self startPin:nil]; return; }
    _draft.place=s.selectedItem.tag;
    _draft.display=_draft.fixed ? PCScreenID(_window.screen) : 0;
    _draft.pinX=_draft.pinY=.5;
    [self updateDraft]; [self refreshPage];
}
- (void)startPin:(id)sender {
    [self cancelPin];
    _window.alphaValue=.62;
    _countdown=3;
    _pinButton.title=@"3…";
    __weak PCStudio *weak=self;
    _pinTimer=[NSTimer scheduledTimerWithTimeInterval:1 repeats:YES block:^(NSTimer *timer) {
        PCStudio *s=weak;
        if (!s) { [timer invalidate]; return; }
        if (--s->_countdown<=0) { [s pin]; return; }
        s->_pinButton.title=[NSString stringWithFormat:@"%ld…",(long)s->_countdown];
    }];
}
- (void)pin {
    [self cancelPin];
    _window.alphaValue=1;
    NSPoint now=NSEvent.mouseLocation;
    NSScreen *screen=PCScreen(now,0);
    if (!screen) return;
    NSRect bounds=screen.visibleFrame;
    NSPoint p=PCLocal(now,bounds);
    _draft.place=PCCustom;
    _draft.display=PCScreenID(screen);
    _draft.pinX=fmax(0,fmin(1,p.x/bounds.size.width));
    _draft.pinY=fmax(0,fmin(1,p.y/bounds.size.height));
    [self updateDraft]; [self refreshPage];
}
- (void)actions {
    BOOL cat=_draft.kind==PCCat;
    NSArray *symbols=cat ?
        @[@"drop",@"heart",@"hare",@"speaker.wave.2",@"hand.point.left",@"hand.point.right",@"pawprint",
          @"arrow.triangle.2.circlepath",@"sparkles",@"tornado",@"moon.zzz",@"sunrise",@"bolt"] :
        @[@"arrow.up",@"heart",@"arrow.triangle.2.circlepath",@"megaphone",@"waveform",@"moon.zzz",@"star",
          @"face.smiling",@"figure.run",@"moon.stars",@"sun.max"];
    NSArray *names=cat ? W("petMoves")[_draft.index] : W("figMove");
    NSInteger n=0, cols=cat ? 3 : 2;
    CGFloat step=504./cols;
    for (NSInteger j=0;j<(NSInteger)names.count;j++) {
        if (!cat) {
            if ((j==3 && _draft.group) || (j==4 && !_draft.group)) continue;
            if ((j==6 || j==7) && _draft.model!=0) continue;
            if ((j==8 || j==9) && _draft.kind!=PCDuo) continue;
        }
        PCChoice *b=PCButton(_page,R(21+n%cols*step,134+n/cols*74,step-7,65),
            names[j],PCAction,self,@selector(play:),j+1);
        b.toolTip=names[j];
        b.art=PCSymbol(symbols[j],16);
        n++;
    }
    PCLine(_page,22,512,496);
    PCChoice *test=PCButton(_page,R(374,524,145,38),W("testSound"),PCQuiet,self,@selector(play:),PCTestSound);
    test.art=PCSymbol(@"speaker.wave.2.fill",15);
    _soundCheck=test;
    [self updateVolume];
    footnote(_page,R(24,524,340,48),cat ? (_draft.index<=13 ? W("chase") : _hint.stringValue) : L("点选动作即可预览。滚动鼠标滚轮或双指滑动，可以让伙伴翻滚。|點選動作即可預覽。捲動滑鼠滾輪或雙指滑動，可以讓夥伴翻滾。|Choose an action to preview. Scroll or swipe with two fingers to roll.|アクションを選んでプレビュー。スクロールや二本指で回転。|동작을 선택해 보세요. 스크롤하거나 두 손가락으로 쓸면 굴러요."));
}
- (void)toggleRow:(NSString *)text at:(CGFloat)y value:(BOOL)on tag:(NSInteger)tag {
    PCLabel(_page,R(24,y+5,409,24),text,13,NSFontWeightMedium);
    NSSwitch *s=[[NSSwitch alloc] initWithFrame:R(471,y,46,28)];
    s.state=on ? NSControlStateValueOn : NSControlStateValueOff;
    s.target=self; s.action=@selector(toggle:);
    s.tag=tag; s.accessibilityLabel=text;
    [_page addSubview:s];
}
#ifdef PAW_PACKS
// Read the system status on every visit. A user can change Login Items
// outside the app. Never register during setup, launch or a smoke test.
- (void)loginChanged:(BOOL)enabled {
    if (_model.testing) return;
    SMAppService *service=SMAppService.mainAppService;
    NSError *error=nil;
    BOOL ok=enabled ? [service registerAndReturnError:&error] : [service unregisterAndReturnError:&error];
    [self refreshPage];
    if (!ok || (enabled && service.status==SMAppServiceStatusRequiresApproval)) {
        NSAlert *a=[NSAlert new];
        a.messageText=L("登录时启动 PawCursor|登入時啟動 PawCursor|Launch PawCursor at login|ログイン時に起動|로그인 시 시작");
        a.informativeText=error.localizedDescription ?: L("请在系统设置的登录项中允许 PawCursor。|請在系統設定的登入項目中允許 PawCursor。|Allow PawCursor in System Settings under Login Items.|システム設定のログイン項目で PawCursor を許可してください。|시스템 설정의 로그인 항목에서 PawCursor를 허용하세요.");
        [a addButtonWithTitle:L("登录项|登入項目|Login Items|ログイン項目|로그인 항목")];
        [a addButtonWithTitle:L("关闭|關閉|Close|閉じる|닫기")];
        [a beginSheetModalForWindow:_window completionHandler:^(NSModalResponse choice){
            if (choice==NSAlertFirstButtonReturn) [SMAppService openSystemSettingsLoginItems];
        }];
    }
}
#endif
- (void)toggle:(NSSwitch *)s {
    BOOL on=s.state==NSControlStateValueOn;
    switch (s.tag) {
        case 1: _model.play=on; break;
        case 2: _model.trail=on; break;
        case 3: _model.yarn=on; break;
        case 4: _model.muted=on; break;
        case 5: _model.shortcut=on; break;
        case 6: [_host togglePause]; return;
        case 7: _model.reduced=on; break;
        case 9: _model.outline=on; break;
        case 10: _model.pointerPolicy=(_model.pointerPolicy&~1)|(on?0:1); break;
        case 11: _model.pointerPolicy=(_model.pointerPolicy&~8)|(on?0:8); break;
        case 12: _model.keepClear=on; break;
#ifdef PAW_PACKS
        case 13: [self loginChanged:on]; return;
#endif
        case 8:
            _model.findSpace=on;
            if (on && !_model.testing && !CGPreflightScreenCaptureAccess()) CGRequestScreenCaptureAccess();
            break;
    }
    [_host changed]; [self updateVolume]; [self refreshPage];
}
- (void)chooseToy:(NSButton *)b {
    if (b.tag==6 && !_model.custom) { [self import:nil]; return; }
    _model.toy=b.tag;
    [_stage clearTrail];
    [_host changed]; [self refreshPage];
}
- (void)import:(id)sender {
    NSOpenPanel *panel=NSOpenPanel.openPanel;
    panel.allowedContentTypes=@[UTTypePNG];
    panel.allowsMultipleSelection=NO;
    panel.canChooseDirectories=NO;
    [panel beginSheetModalForWindow:_window completionHandler:^(NSModalResponse response) {
        if (response!=NSModalResponseOK) return;
        if (![self.model importPNG:panel.URL]) {
            NSAlert *alert=[NSAlert new];
            alert.messageText=[self.model local:@"无法读取这张 PNG 图片。|無法讀取這張 PNG 圖片。|Could not read this PNG file.|この PNG を読み込めません。|PNG를 읽을 수 없습니다."];
            [alert beginSheetModalForWindow:self.window completionHandler:nil];
            return;
        }
        [self.host changed]; [self refreshPage];
    }];
}
- (void)toys {
    footnote(_page,R(23,90,494,47),L("选一只小伙伴试试。玩具跟在指针旁，系统箭头和点击位置保持原样。|選一隻小夥伴試試。玩具跟在游標旁，系統箭頭和點擊位置保持原樣。|Pick a pet to play. Toys follow the pointer without changing its click position.|仲間を選んで遊んでみよう。クリック位置は変わりません。|친구를 골라 보세요. 장난감은 클릭 위치를 바꾸지 않고 포인터를 따라갑니다."));
    for (NSInteger i=0;i<7;i++) {
        PCChoice *b=PCButton(_page,R(21+(i%4)*126,132+(i/4)*104,120,97),W("toy")[i],
            PCGallery,self,@selector(chooseToy:),i);
        b.art=[_model toyImage:i]; b.picked=i==_model.toy;
    }
    PCChoice *upload=PCButton(_page,R(399,236,120,97),W("openFile"),PCGallery,self,@selector(import:),0);
    upload.art=PCSymbol(@"photo.badge.plus",28);
    upload.toolTip=@"PNG";
    PCLine(_page,22,355,496);
    [self toggleRow:W("reaction") at:383 value:_model.play tag:1];
    [self toggleRow:W("trail") at:439 value:_model.trail tag:2];
    [self toggleRow:W("yarn") at:495 value:_model.yarn tag:3];
}
- (void)language:(NSPopUpButton *)s {
    _model.language=s.indexOfSelectedItem;
    [_host changed]; [self refresh];
}
- (void)restore:(id)sender {
    if (_model.previous) [_host apply:_model.previous];
}
- (void)distanceChanged:(NSPopUpButton *)sender {
    _model.distance=sender.indexOfSelectedItem;
    [_host changed];
}
- (NSString *)sampleStatus {
    if (!_model.findSpace) return W("shapeOnly");
    if (!_model.testing && !CGPreflightScreenCaptureAccess())
        return L("未获录屏权限，按距离跟随。可在系统设置中允许后重开应用。|未獲錄影權限，依距離跟隨。可在系統設定允許後重開。|Distance only. Allow Screen Recording in System Settings and reopen the app.|権限がないため距離で追従。画面収録を許可して再起動してください。|거리만 사용 중이에요. 화면 기록을 허용하고 다시 실행하세요.");
    if (_model.reduced || _draft.place!=PCSmart) return W("sampleIdle");
    if (_model.sampleState==2) return W("sampleFailed");
    if (!_model.samples) return W("sampleReady");
    NSString *label=[W("samples") stringByReplacingOccurrencesOfString:@"{0}" withString:@(_model.samples).stringValue];
    label=[label stringByReplacingOccurrencesOfString:@"{1}" withString:[NSString stringWithFormat:@"%.1f",_model.sampleTenths*.1]];
    return _model.sampleState==1 ? [label stringByAppendingFormat:@"  ·  %@",W("cooling")] : label;
}
#ifdef PAW_PACKS
- (void)openUpdates:(id)sender { [_host openUpdates]; }
- (void)setUpdateAvailable:(BOOL)available {
    _updateAvailable=available;
    _updateButton.picked=available;
    _updateButton.title=available ? L("有可用更新|有可用更新|Update available|更新あり|업데이트 가능") :
        L("检查更新|檢查更新|Updates|アップデート|업데이트");
    _updateButton.accessibilityLabel=_updateButton.title;
}
#endif
- (void)textPolicyChanged:(NSPopUpButton *)sender {
    _model.pointerPolicy=(_model.pointerPolicy&~6)|(sender.indexOfSelectedItem<<1);
    [_host changed];
}
- (void)preferences {
#ifdef PAW_PACKS
    PCLabel(_page,R(24,101,119,22),L("界面语言|介面語言|Language|言語|언어"),13,NSFontWeightMedium);
    _updateButton=PCButton(_page,R(149,92,162,35),@"",PCQuiet,self,@selector(openUpdates:),0);
    _updateButton.art=PCSymbol(@"arrow.down.circle",15);
    [self setUpdateAvailable:_updateAvailable];
#else
    PCLabel(_page,R(24,101,276,22),W("language"),13,NSFontWeightMedium);
#endif
    NSPopUpButton *languages=[[NSPopUpButton alloc] initWithFrame:R(328,95,192,31) pullsDown:NO];
    [languages addItemsWithTitles:_model.data[@"languages"]];
    [languages selectItemAtIndex:_model.language];
    languages.target=self; languages.action=@selector(language:);
    languages.accessibilityLabel=W("language");
    [_page addSubview:languages];
    PCLine(_page,22,132,496);
    [self toggleRow:W("mute") at:139 value:_model.muted tag:4];
    [self toggleRow:L("暂停桌面伙伴|暫停桌面夥伴|Pause desktop companion|デスクトップの仲間を一時停止|데스크톱 친구 일시정지") at:176 value:_model.paused tag:6];
    [self toggleRow:L("用 ⌥ P 打开或收起控制台|用 ⌥ P 開啟或收起控制台|Toggle Studio with ⌥ P|⌥ P でパネルを開閉|⌥ P로 패널 열고 닫기") at:213 value:_model.shortcut tag:5];
    NSString *tip=_model.shortcut && !_model.hotkeyAvailable ?
        L("快捷键被占用。可从菜单栏的爪印打开控制台。|快速鍵被占用。可從選單列的爪印開啟控制台。|Shortcut unavailable. Use the paw in the menu bar.|ショートカットは使用中です。メニューバーから開けます。|단축키 사용 중입니다. 메뉴 막대에서 열어 주세요.") :
        L("从菜单栏的爪印可切换伙伴。按住 ⌥ 点按相当于点击中键。|從選單列的爪印可切換夥伴。按住 ⌥ 點按相當於中鍵。|Use the menu bar paw to switch. Option-click works like a middle click.|メニューバーの肉球で切り替え。⌥ ＋クリックは中クリックです。|메뉴 막대 발바닥으로 전환하세요. ⌥ 클릭은 가운데 클릭입니다.");
#ifdef PAW_PACKS
    SMAppServiceStatus login=_model.testing ? SMAppServiceStatusNotRegistered : SMAppService.mainAppService.status;
    NSString *label=login==SMAppServiceStatusRequiresApproval ?
        L("登录时启动 · 等待系统批准|登入時啟動 · 等待系統批准|Start at login · approval pending|ログイン時に起動 · 承認待ち|로그인 시 시작 · 승인 대기") :
        L("登录时自动启动|登入時自動啟動|Start at login|ログイン時に起動|로그인 시 시작");
    [self toggleRow:label at:249 value:login==SMAppServiceStatusEnabled||login==SMAppServiceStatusRequiresApproval tag:13];
    for (NSView *v in _page.subviews)if ([v isKindOfClass:NSSwitch.class] && v.tag==5) v.toolTip=tip;
#else
    footnote(_page,R(24,246,493,34),tip);
#endif
    PCLine(_page,22,284,496);
    [self toggleRow:W("reduce") at:290 value:_model.reduced tag:7];
    [self toggleRow:L("身体描边|身體描邊|Body outline|体のふちどり|몸 윤곽선") at:326 value:_model.outline tag:9];
    if (_draft.place==PCClassicFollow) {
        [self toggleRow:W("keepClear") at:358 value:_model.keepClear tag:12];
        [self toggleRow:W("dragGuard") at:389 value:!(_model.pointerPolicy&1) tag:10];
        [self toggleRow:W("markClick") at:420 value:!(_model.pointerPolicy&8) tag:11];
        PCLabel(_page,R(24,457,298,24),W("textRegion"),13,NSFontWeightMedium);
        NSPopUpButton *policy=[[NSPopUpButton alloc] initWithFrame:R(328,452,192,31) pullsDown:NO];
        [policy addItemsWithTitles:W("textChoices")];
        [policy selectItemAtIndex:(_model.pointerPolicy&6)/2];
        policy.target=self;policy.action=@selector(textPolicyChanged:);
        policy.accessibilityLabel=W("textRegion");
        [_page addSubview:policy];
        policy.toolTip=W("textHint");
    } else {
    PCLabel(_page,R(24,367,279,24),W("distance"),13,NSFontWeightMedium);
    NSPopUpButton *distance=[[NSPopUpButton alloc] initWithFrame:R(328,362,192,31) pullsDown:NO];
    [distance addItemsWithTitles:W("distances")];
    [distance selectItemAtIndex:_model.distance];
    distance.target=self;distance.action=@selector(distanceChanged:);
    distance.accessibilityLabel=W("distance");
    [_page addSubview:distance];
    [self toggleRow:W("nearby") at:397 value:_model.findSpace tag:8];
    NSString *permission=L("需录屏权限。|需錄影權限。|Requires Screen Recording. |画面収録の権限が必要です。|화면 기록 권한이 필요해요. ");
    footnote(_page,R(24,428,494,36),[NSString stringWithFormat:@"%@%@ %@",permission,W("sampleHint"),W("localHint")]);
    footnote(_page,R(24,464,494,32),[self sampleStatus]);
    }
    PCLine(_page,22,497,496);
    if (_model.previous) {
        NSString *back=[NSString stringWithFormat:@"%@  %@",W("back"),[_model name:_model.previous]];
        PCChoice *b=PCButton(_page,R(20,505,290,43),back,PCQuiet,self,@selector(restore:),0);
        b.art=PCSymbol(@"arrow.uturn.backward",14);
    }
    PCButton(_page,R(317,505,203,43),W("quit"),PCQuiet,NSApp,@selector(terminate:),0);
}
@end
