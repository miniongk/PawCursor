#import "App.h"
#import <Carbon/Carbon.h>
#ifdef PAW_PACKS
#import <UniformTypeIdentifiers/UniformTypeIdentifiers.h>
#endif

static OSStatus shortcutPressed(EventHandlerCallRef handler, EventRef event, void *data) {
    EventHotKeyID key;
    if (GetEventParameter(event,kEventParamDirectObject,typeEventHotKeyID,NULL,sizeof(key),NULL,&key)!=noErr ||
        key.signature!='PCur' || key.id!=1) return eventNotHandledErr;
    [(__bridge PCApp *)data flipStudio];
    return noErr;
}

// currentSystemCursor can return a fresh object for the same cursor.
// Compare the cursor itself, never an image of the desktop or editor.
static BOOL samePointer(NSCursor *cursor, NSCursor *sample) {
    if (!cursor || !sample) return NO;
    if ([cursor isEqual:sample]) return YES;
    if (!NSEqualPoints(cursor.hotSpot,sample.hotSpot) || !NSEqualSizes(cursor.image.size,sample.image.size)) return NO;
    return [cursor.image.TIFFRepresentation isEqualToData:sample.image.TIFFRepresentation];
}

int PCClassifyPointer(NSCursor *shape) {
    if (!shape) return PCShapeUnavailable;
    if (samePointer(shape,NSCursor.arrowCursor) || samePointer(shape,NSCursor.pointingHandCursor)) return 0;
    if (samePointer(shape,NSCursor.IBeamCursor) || samePointer(shape,NSCursor.IBeamCursorForVerticalLayout))
        return PCTextCursor;
    if (samePointer(shape,NSCursor.crosshairCursor) || samePointer(shape,NSCursor.resizeLeftRightCursor) ||
        samePointer(shape,NSCursor.resizeUpDownCursor) || samePointer(shape,NSCursor.resizeLeftCursor) ||
        samePointer(shape,NSCursor.resizeRightCursor) || samePointer(shape,NSCursor.resizeUpCursor) ||
        samePointer(shape,NSCursor.resizeDownCursor)) return PCPrecision;
    return 0;
}

enum { PCScreenAsleep=1, PCSystemAsleep=2, PCSessionInactive=4 };

@implementation PCApp {
    EventHotKeyRef _shortcut;
    EventHandlerRef _handler;
    id _monitor, _motion;
    NSTimer *_timer;
    PawTimeline _timeline;
    CFTimeInterval _firstTick;
    CFTimeInterval _deadline, _lastScroll, _lastPress[3], _pressedAt;
    NSPoint _cursor, _origin;
    uint32_t _display;
    NSInteger _buttons, _wheel, _action, _rest;
    NSUInteger _down, _suspended;
    BOOL _reset, _drag, _lastStage, _menuOpen, _manualTest, _closing, _drawing, _desktopProbe;
    NSInteger _menuLanguage, _soundRole;
    int _foreground;
    CFTimeInterval _nextFocus, _nextShape;
    int _pointerFlags;
#ifdef PAW_PACKS
    NSTimer *_packTimer;
    BOOL _exchanging, _showImported;
    NSString *_previewKey;
#endif
}

#ifdef PAW_PACKS
- (int)packageOperation:(int)operation path:(NSString *)path output:(NSString **)output {
    char bytes[8192]={0};
    int status=_packs(operation,path.UTF8String,bytes,(int)sizeof(bytes));
    bytes[sizeof(bytes)-1]=0;
    if (output) *output=status==1 ? [NSString stringWithUTF8String:bytes] : nil;
    if (status<0) NSLog(@"PawCursor package operation %d failed",operation);
    return status;
}
- (PCPackCatalog *)nextCatalog {
    // Collect all resources before acknowledging a new renderer snapshot.
    // No PawTick may observe a half-published catalog.
    _exchanging=YES;
    BOOL pending=NO;
    @try {
        NSString *directory=nil;
        if ([self packageOperation:PCPoll path:nil output:&directory]!=1) return nil;
        pending=YES;
        PCPackCatalog *catalog=[PCPackCatalog readDirectory:directory];
        if (!catalog || [self packageOperation:PCCommit path:nil output:NULL]!=1) return nil;
        pending=NO;
        return catalog;
    } @catch (NSException *error) {
        NSLog(@"Cannot read companion catalog: %@",error.name);
        return nil;
    } @finally {
        if (pending) [self packageOperation:PCAbort path:nil output:NULL];
        _exchanging=NO;
    }
}
- (BOOL)pollPackages {
    if (_closing || _exchanging || _menuOpen || _studio.catalogBusy || _suspended) return NO;
    PCPackCatalog *catalog=[self nextCatalog];
    if (!catalog) return NO;
    [_model useCatalog:catalog];
    [_studio catalogChanged];
    // The closed status menu can own copies of portraits from an older
    // generation. Its delegate will rebuild the rows on the next opening.
    [_item.menu removeAllItems];
    [self resetInput];
    [self configureMenu];
    if (_previewKey) {
        if (_showImported && !self.onStage && [catalog previewForKey:_previewKey]) [self open];
        if (self.onStage) [_studio previewPack:_previewKey];
        _previewKey=nil;
        _showImported=NO;
    }
    return YES;
}
- (NSString *)companionDirectory {
    NSString *directory=nil;
    if ([self packageOperation:PCFolder path:nil output:&directory]!=1 || !directory.isAbsolutePath) return nil;
    return directory;
}
- (BOOL)importPack:(NSString *)path {
    if (!path.isAbsolutePath || _exchanging) return NO;
    NSString *key=nil;
    if ([self packageOperation:PCImport path:path output:&key]!=1 || !key.length) return NO;
    _previewKey=key;
    _showImported=!self.onStage;
    [self pollPackages];
    return YES;
}
- (void)packageError {
    NSAlert *alert=[NSAlert new];
    alert.messageText=[_model local:@"无法添加小伙伴。请检查伙伴包和目录。|無法新增小夥伴。請檢查夥伴包和目錄。|Check the companion package and folder.|仲間のパッケージとフォルダーを確認してください。|친구 패키지와 폴더를 확인하세요."];
    if (self.onStage && !_studio.window.attachedSheet)
        [alert beginSheetModalForWindow:_studio.window completionHandler:nil];
    else [alert runModal];
}
- (void)addCompanion:(id)sender {
    NSOpenPanel *panel=NSOpenPanel.openPanel;
    UTType *type=[UTType typeWithFilenameExtension:@"paw"];
    if (type) panel.allowedContentTypes=@[type];
    panel.allowsMultipleSelection=NO;
    panel.canChooseDirectories=NO;
    void (^done)(NSModalResponse)=^(NSModalResponse response) {
        if (response==NSModalResponseOK && ![self importPack:panel.URL.path]) [self packageError];
    };
    if (self.onStage) [panel beginSheetModalForWindow:_studio.window completionHandler:done];
    else done([panel runModal]);
}
- (void)openCompanions:(id)sender {
    NSString *directory=[self companionDirectory];
    if (!directory || ![NSWorkspace.sharedWorkspace openURL:[NSURL fileURLWithPath:directory isDirectory:YES]])
        [self packageError];
}
#endif

- (void)applicationDidFinishLaunching:(NSNotification *)note {
#ifdef PAW_PACKS
    PCPackCatalog *initial=[self nextCatalog];
    _model=[[PCModel alloc] initForTest:_testing catalog:initial];
#else
    _model=[[PCModel alloc] initForTest:_testing];
#endif
    if (!_model || NSScreen.screens.count==0) {
        fprintf(stderr,"Missing catalog or WindowServer display\n");
        [self finishTest:3]; return;
    }
    _sound=[[PCSound alloc] initWithNames:_model.data[@"sounds"]];
    _pet=[PCOverlay new];
    _rear=[PCOverlay new];
    _rear.level=_pet.level-1;
    _accessory=[PCOverlay new];
    _accessory.level=_pet.level+1;
    _studio=[[PCStudio alloc] initWithModel:_model];
    _studio.host=self;
#ifdef PAW_PACKS
    _updates=[[PCUpdates alloc] initWithModel:_model bridge:_update];
    _home=[[PCHome alloc] initWithApp:self bridge:_studioCall];
    __weak PCApp *owner=self;
    _updates.availabilityChanged=^(BOOL available) {
        owner.studio.updateAvailable=available;
        [owner configureMenu];
    };
#endif
    _item=[NSStatusBar.systemStatusBar statusItemWithLength:NSSquareStatusItemLength];
    NSString *glyphPath=[NSBundle.mainBundle pathForResource:@"TrayTemplate" ofType:@"png"];
    NSImage *glyph=glyphPath ? [[NSImage alloc] initWithContentsOfFile:glyphPath] : nil;
    glyph.size=NSMakeSize(17,17);
    _item.button.image=glyph ?: PCSymbol(@"pawprint.fill",16);
    _item.button.image.template=YES;
    if (!_item.button.image) _item.button.title=@"P";
    _item.button.accessibilityLabel=@"PawCursor";
    NSMenu *menu=[[NSMenu alloc] initWithTitle:@"PawCursor"];
    menu.delegate=self;
    menu.autoenablesItems=NO;
    _item.menu=menu;
    [self configureMenu];
    [self applicationMenu];
    [self resetInput];
    if (!_testing) {
        [self observers];
        [self registerShortcut];
#ifdef PAW_PACKS
        [_updates schedule];
#endif
    }
    // A separate smoke process measures normal desktop startup before the
    // gallery, audio and Studio stress tests populate their caches.
    _desktopProbe=_testing && [NSProcessInfo.processInfo.environment[@"PAW_QA_DESKTOP_ONLY"] isEqual:@"1"];
    if (!_desktopProbe && (_testing || _model.firstLaunch)) [self open];
    else [self timer];
    if (_testing) [self waitForFirstFrames:CACurrentMediaTime()];
}
- (void)waitForFirstFrames:(CFTimeInterval)start {
    // Wait for actual frames, not an assumed launch time. A cold WindowServer
    // and the first decode of the sprite atlas can outlast a fixed delay.
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW,150*NSEC_PER_MSEC),dispatch_get_main_queue(),^{
        @autoreleasepool {
            double elapsed=CACurrentMediaTime()-start;
            BOOL ready=self->_desktopProbe ? self.pet.canvas.picture.valid : self.studio.stage.picture.valid;
            if ((self.frames<6 || !ready) && elapsed<15) {
                [self waitForFirstFrames:start];
                return;
            }
            fprintf(stdout,"AppKit launch in %.2fs: %ld frames, timer=%d, visible=%d, screen=%d, image=%d.\n",
                elapsed,(long)self.frames,self->_timer.valid,self.onStage,
                self.studio.window.screen!=nil,ready);
            fflush(stdout);
            self->_manualTest=YES;
            [self->_timer invalidate]; self->_timer=nil;
            @try { if (self->_desktopProbe) [self smokeDesktop]; else [self smoke]; }
            @catch (NSException *e) { NSLog(@"Smoke test failed: %@",e); [self finishTest:4]; }
        }
    });
}
- (void)observers {
    NSNotificationCenter *workspace=NSWorkspace.sharedWorkspace.notificationCenter;
    for (NSNotificationName name in @[NSWorkspaceScreensDidSleepNotification,NSWorkspaceScreensDidWakeNotification,
        NSWorkspaceWillSleepNotification,NSWorkspaceDidWakeNotification,
        NSWorkspaceSessionDidResignActiveNotification,NSWorkspaceSessionDidBecomeActiveNotification])
        [workspace addObserver:self selector:@selector(powerChanged:) name:name object:nil];
    [NSNotificationCenter.defaultCenter addObserver:self selector:@selector(layoutChanged:)
        name:NSApplicationDidChangeScreenParametersNotification object:nil];
}
- (void)layoutChanged:(NSNotification *)n { [self resetInput]; [self wakeFrame]; }
- (void)powerChanged:(NSNotification *)n {
    // Screen sleep, machine sleep and fast user switching can overlap.
    // A single wake notification must not resume an inactive session.
    BOOL wasSuspended=_suspended!=0;
    if ([n.name isEqual:NSWorkspaceScreensDidSleepNotification]) _suspended|=PCScreenAsleep;
    if ([n.name isEqual:NSWorkspaceScreensDidWakeNotification]) _suspended&=~PCScreenAsleep;
    if ([n.name isEqual:NSWorkspaceWillSleepNotification]) _suspended|=PCSystemAsleep;
    if ([n.name isEqual:NSWorkspaceDidWakeNotification]) _suspended&=~PCSystemAsleep;
    if ([n.name isEqual:NSWorkspaceSessionDidResignActiveNotification]) _suspended|=PCSessionInactive;
    if ([n.name isEqual:NSWorkspaceSessionDidBecomeActiveNotification]) _suspended&=~PCSessionInactive;
    if (wasSuspended==(_suspended!=0)) return;
    if (_suspended) [_studio cancelPin];
#ifdef PAW_PACKS
    [_updates setSuspended:_suspended!=0];
#endif
    [self resetInput];
    [self timer];
}
- (void)applicationWillTerminate:(NSNotification *)n {
    if (_closing) return;
    [_model save];
    [self cleanUp];
#ifdef PAW_PACKS
    // NSApp terminate: can exit the process without returning through the
    // managed entry point. No UI callbacks may run after releasing the scene.
    if (!_testing && _packs) {
        _packs(PCShutdown,NULL,NULL,0);
        _packs=NULL;
    }
#endif
}
- (void)cleanUp {
    if (_closing) return;
    _closing=YES;
    [_timer invalidate]; _timer=nil;
#ifdef PAW_PACKS
    [_packTimer invalidate]; _packTimer=nil;
    [_updates stop];
    [_home suspend];
    [_home close];
#endif
    if (_motion) { [NSEvent removeMonitor:_motion]; _motion=nil; }
    if (_monitor) { [NSEvent removeMonitor:_monitor]; _monitor=nil; }
    if (_shortcut) { UnregisterEventHotKey(_shortcut); _shortcut=NULL; }
    if (_handler) { RemoveEventHandler(_handler); _handler=NULL; }
    [NSWorkspace.sharedWorkspace.notificationCenter removeObserver:self];
    [NSNotificationCenter.defaultCenter removeObserver:self];
    [_studio close];
    [self hidePet];
    if (_item) [NSStatusBar.systemStatusBar removeStatusItem:_item];
    _item=nil;
}
- (BOOL)applicationShouldHandleReopen:(NSApplication *)app hasVisibleWindows:(BOOL)flag {
    // We select the album or editor ourselves, including in the miniaturized
    // case. A second, default reopen can bring an inactive window forward.
    if (_desktopProbe) fprintf(stdout,"AppKit reopen while sampling, visible=%d.\n",flag);
    [self open]; return NO;
}
- (BOOL)applicationShouldTerminateAfterLastWindowClosed:(NSApplication *)app { return NO; }
- (BOOL)onStage { return _studio.window.visible && !_studio.window.miniaturized; }
- (void)registerShortcut {
    if (_testing) return;
    if (!_model.shortcut && _shortcut) {
        UnregisterEventHotKey(_shortcut); _shortcut=NULL;
    }
    if (_model.shortcut && !_shortcut) {
        if (!_handler) {
            EventTypeSpec spec={ kEventClassKeyboard,kEventHotKeyPressed };
            InstallEventHandler(GetApplicationEventTarget(),shortcutPressed,1,&spec,
                (__bridge void *)self,&_handler);
        }
        EventHotKeyID key={'PCur',1};
        if (_handler && RegisterEventHotKey(kVK_ANSI_P,optionKey,key,GetApplicationEventTarget(),0,&_shortcut)!=noErr)
            _shortcut=NULL;
    }
    _model.hotkeyAvailable=_shortcut!=NULL;
}
- (void)trackMouse {
    // Mouse events only. Sampling buttons as well covers a slow or unavailable
    // global monitor. A short debounce merges the two reports of one press.
    __weak PCApp *weak=self;
    NSEventMask mask=NSEventMaskLeftMouseDown|NSEventMaskRightMouseDown|
        NSEventMaskOtherMouseDown|NSEventMaskScrollWheel;
    _monitor=[NSEvent addGlobalMonitorForEventsMatchingMask:mask handler:^(NSEvent *e) {
        PCApp *s=weak;
        if (!s || s.onStage ||
#ifdef PAW_PACKS
            s.home.visible ||
#endif
            s.model.paused || s->_closing || s->_suspended || s->_menuOpen) return;
        if (e.type==NSEventTypeScrollWheel) {
            int delta=PCScrollEvent(NULL,e);
            if (delta) [s react:0 scroll:delta];
        } else if (e.buttonNumber>=0 && e.buttonNumber<=2) {
            [s react:PCButtons(1u<<e.buttonNumber,e.modifierFlags) scroll:0];
        }
    }];
}
- (void)wakeOnMovement:(BOOL)enabled {
    // Only subscribe during a long desktop wait. Active animation already
    // samples the pointer, and should not dispatch a high-rate mouse stream.
    if (!enabled && _motion) { [NSEvent removeMonitor:_motion]; _motion=nil; }
    if (!enabled || _motion) return;
    __weak PCApp *weak=self;
    _motion=[NSEvent addGlobalMonitorForEventsMatchingMask:NSEventMaskMouseMoved|NSEventMaskLeftMouseDragged
        handler:^(NSEvent *e) { [weak wakeFrame]; }];
}
- (void)react:(NSInteger)bits scroll:(NSInteger)scroll {
    if (_closing || _suspended) return;
    CFTimeInterval now=CACurrentMediaTime();
    for (int i=0;i<3;i++) if ((bits & (1<<i)) && now-_lastPress[i]>.038) {
        _buttons|=1<<i; _lastPress[i]=now;
    }
    if (scroll && now-_lastScroll>.044) { _wheel=scroll; _lastScroll=now; }
    if (_buttons || _wheel) [self wakeFrame];
}
- (void)resetInput {
    _timeline=(PawTimeline){0};
    _reset=YES; _buttons=_wheel=_action=_rest=0; _drag=NO;
    _pressedAt=_lastScroll=_nextFocus=_nextShape=0;
    memset(_lastPress,0,sizeof(_lastPress));
    _down=NSEvent.pressedMouseButtons&7;
    _display=0;
    [_sound stop]; [_accessory.canvas clearTrail]; [_studio.stage clearTrail];
}
- (void)hidePet {
    if (_pet.visible) [_pet orderOut:nil];
    if (_rear.visible) [_rear orderOut:nil];
    if (_accessory.visible) [_accessory orderOut:nil];
    _pet.canvas.picture=nil;
    _rear.canvas.picture=nil;
    _accessory.canvas.toy=nil;
    [_sound stop];
}
- (void)armAfter:(CFTimeInterval)delay {
    delay=fmax(.001,fmin(.25,delay));
    _deadline=CACurrentMediaTime()+delay;
    _timer.tolerance=fmin(.005,delay*.05);
    CFRunLoopTimerSetNextFireDate((__bridge CFRunLoopTimerRef)_timer,CFAbsoluteTimeGetCurrent()+delay);
}
- (void)wakeFrame {
    if (!_timer || _drawing || _closing) return;
    CFTimeInterval now=CACurrentMediaTime();
    double delay=paw_host_wait_us(&_timeline,now,0)*.000001;
#ifdef PAW_PACKS
    if (_home.visible) delay=1./60;
#endif
    if (_deadline>now+delay+.0005) [self armAfter:delay];
}
- (void)timerFired:(NSTimer *)timer {
    if (_timer!=timer || _drawing || _closing) return;
    NSInteger before=_frames;
    CFTimeInterval at=CACurrentMediaTime();
    if (_testing) {
        if (!_timerTicks) _firstTick=at;
        _timerTicks++;
        _timerSpan=at-_firstTick;
    }
    _drawing=YES;
    @try { [self drawAt:at]; }
    @finally { _drawing=NO; }
    if (_timer!=timer) return;
    CFTimeInterval now=CACurrentMediaTime();
    double delay=paw_host_wait_us(&_timeline,now,(int32_t)_rest)*.000001;
    // Do not spin if the screen has disappeared or the catalog is busy.
    if (_frames==before && delay==0) delay=.060;
#ifdef PAW_PACKS
    if (!_testing) {
        double homeDelay=_home.nextWake-now;
        delay=_home.visible ? homeDelay : fmin(delay,homeDelay);
    }
#endif
    [self armAfter:delay];
}
- (void)timer {
    if (_manualTest || _closing) return;
    BOOL editing=self.onStage;
#ifdef PAW_PACKS
    editing|=_home.visible;
    // NativeStudio cannot replace a catalog while a book is open or
    // parked. Continue to watch for installs on the paused desktop.
    BOOL watch=!_testing && !_suspended && !_home.visible && !_home.parked;
    if (!watch) { [_packTimer invalidate]; _packTimer=nil; }
    else if (!_packTimer) {
        __weak PCApp *weak=self;
        _packTimer=[NSTimer scheduledTimerWithTimeInterval:.5 repeats:YES block:^(NSTimer *timer) {
            @autoreleasepool { [weak pollPackages]; }
        }];
        _packTimer.tolerance=.1;
    }
    if (_suspended || _model.paused) [_home suspend];
#endif
    BOOL desktop=!_testing && !_suspended && !editing && !_model.paused;
    if (desktop && !_monitor) [self trackMouse];
    if (!desktop) {
        [self wakeOnMovement:NO];
        if (_monitor) { [NSEvent removeMonitor:_monitor]; _monitor=nil; }
    }
    if (_suspended || (!editing && _model.paused)) {
        [_timer invalidate]; _timer=nil;
        [self hidePet];
        return;
    }
    if (_timer) { [self wakeFrame]; return; }
    // Retain one timer in common modes throughout tracking and modal loops.
    // Re-arm it from the monotonic deadline after each frame, including the
    // time already spent in the renderer. The interval is only a fallback.
    __weak PCApp *weak=self;
    _timer=[NSTimer timerWithTimeInterval:.25 repeats:YES block:^(NSTimer *timer) {
        @autoreleasepool { [weak timerFired:timer]; }
    }];
    [self armAfter:1./60];
    [NSRunLoop.mainRunLoop addTimer:_timer forMode:NSRunLoopCommonModes];
}
- (void)changed {
    [_model save];
#ifdef PAW_PACKS
    [_home sync];
#endif
    if (_menuLanguage!=_model.language) [self applicationMenu];
    [self registerShortcut];
    [self configureMenu];
    [self timer];
}
- (void)configureMenu {
    _item.button.appearsDisabled=_model.paused;
    NSString *status=_model.paused ? _model.words[@"paused"] : [_model name:_model.live];
#ifdef PAW_PACKS
    BOOL update=_updates.available || _updates.appAvailable;
    if (_item.button.image) {
        _item.length=update ? NSVariableStatusItemLength : NSSquareStatusItemLength;
        _item.button.imagePosition=update ? NSImageLeft : NSImageOnly;
        _item.button.title=update ? @"•" : @"";
    }
    if (update) status=[_model local:@"有可用更新|有可用更新|Update available|更新あり|업데이트 가능"];
#endif
    _item.button.toolTip=[NSString stringWithFormat:@"PawCursor  ·  %@",status];
}
- (void)open {
    if (_closing) return;
#ifdef PAW_PACKS
    if (!_testing && !_home.failed && !self.onStage && !_previewKey) {
        [self hidePet]; [self resetInput];
        [_home open];
        [self timer];
        [_updates offerOnOpen];
        return;
    }
    [self openEditor];
}
- (void)homeClosed {
    [self resetInput]; [self configureMenu]; [self timer];
}
- (void)openEditor {
    if (_closing) return;
    if (_home.visible) [_home park];
#endif
    [self hidePet];
    [self resetInput];
    [_studio show];
    [self timer];
#ifdef PAW_PACKS
    if (!_previewKey && !_studio.catalogBusy) [_updates offerOnOpen];
#endif
}
- (void)dismiss {
    if (_studio.window.attachedSheet) return;
#ifdef PAW_PACKS
    // Closing the Studio during an import also cancels its pending preview.
    _previewKey=nil; _showImported=NO;
#endif
    [_studio close];
#ifdef PAW_PACKS
    if (_home.parked) [_home open];
#endif
    [self resetInput];
    [self timer];
}
- (void)flipStudio {
#ifdef PAW_PACKS
    if (_home.visible && _home.window.keyWindow) { [_home requestClose]; return; }
#endif
    if (_studio.window.attachedSheet) return;
    if (self.onStage && _studio.window.keyWindow) [self dismiss];
    else [self open];
}
- (void)apply:(PCPick *)pick {
    if (!pick || _studio.window.attachedSheet) return;
    if (self.onStage && pick==_studio.draft)
        [_model select:pick outfits:_studio.draftOutfits];
    else [_model select:pick];
#ifdef PAW_PACKS
    if (_home.visible) { [_home sync]; [self configureMenu]; return; }
#endif
    [self dismiss];
    [self configureMenu];
}
- (void)playAction:(NSInteger)action { _action=action; [self wakeFrame]; }
- (void)togglePause {
    _model.paused=!_model.paused;
    [self resetInput]; [self hidePet];
    if (self.onStage) [_studio refresh];
    [self changed];
}
- (void)togglePauseMenu:(id)sender { [self togglePause]; }
- (void)toggleMuteMenu:(id)sender {
    _model.muted=!_model.muted;
    if (_model.muted) [_sound stop];
    if (self.onStage) [_studio refresh];
    [self changed];
}
- (void)showMenu:(id)sender { [self open]; }
- (void)backMenu:(id)sender { [self apply:_model.previous]; }
- (void)switchMenu:(NSMenuItem *)sender { [self apply:_model.slots[sender.tag]]; }
#ifdef PAW_PACKS
- (void)openUpdates { [_updates show]; }
- (void)showUpdates:(id)sender { [self openUpdates]; }
- (void)checkApp:(id)sender { [_updates checkCompanions:NO]; }
- (void)checkCompanions:(id)sender { [_updates checkCompanions:YES]; }
- (BOOL)overUpdates:(NSPoint)point {
    NSPanel *panel=_updates.panel;
    return panel.visible && (NSPointInRect(point,panel.frame) ||
        (panel.attachedSheet && NSPointInRect(point,panel.attachedSheet.frame)));
}
#endif
- (void)dismissMenu:(id)sender {
#ifdef PAW_PACKS
    if (_updates.panel.attachedSheet) return;
    if (_updates.panel.keyWindow) { [_updates.panel performClose:sender]; return; }
    if (_home.visible) { [_home requestClose]; return; }
#endif
    [self dismiss];
}
- (void)applicationMenu {
    _menuLanguage=_model.language;
    NSMenu *bar=[NSMenu new];
    NSMenuItem *top=[NSMenuItem new];
    [bar addItem:top];
    top.submenu=[[NSMenu alloc] initWithTitle:@"PawCursor"];
#ifdef PAW_PACKS
    NSString *updates=[_model local:@"检查更新…|檢查更新…|Updates…|アップデート…|업데이트…"];
    [top.submenu addItemWithTitle:updates action:@selector(showUpdates:) keyEquivalent:@""].target=self;
#endif
    NSString *hide=[_model local:@"收起控制台|收起控制台|Close Studio|パネルを閉じる|패널 닫기"];
    NSMenuItem *close=[top.submenu addItemWithTitle:hide action:@selector(dismissMenu:) keyEquivalent:@"w"];
    close.target=self;
    [top.submenu addItemWithTitle:_model.words[@"quit"] action:@selector(terminate:) keyEquivalent:@"q"];
    NSApp.mainMenu=bar;
}
- (void)menuWillOpen:(NSMenu *)menu { _menuOpen=YES; [self wakeFrame]; }
- (void)menuDidClose:(NSMenu *)menu {
    _menuOpen=NO;
    _down=NSEvent.pressedMouseButtons&7;
    [self wakeFrame];
#ifdef PAW_PACKS
    if (_model.catalog) for (NSMenuItem *item in menu.itemArray)
        if (item.action==@selector(switchMenu:)) item.image=nil;
#endif
}
- (void)menuNeedsUpdate:(NSMenu *)menu {
    [menu removeAllItems];
    NSDictionary *w=_model.words;
    NSMenuItem *(^row)(NSString *, NSString *, SEL)=^NSMenuItem *(NSString *title, NSString *icon, SEL sel) {
        NSMenuItem *m=[menu addItemWithTitle:title action:sel keyEquivalent:@""];
        m.target=self;
        if (icon) m.image=PCSymbol(icon,14);
        return m;
    };
    NSMenuItem *show=row(w[@"show"],@"macwindow",@selector(showMenu:));
    if (_model.hotkeyAvailable) show.title=[show.title stringByAppendingString:@"     ⌥ P"];
    if (_model.previous) {
        row([NSString stringWithFormat:@"%@  %@",w[@"back"],[_model name:_model.previous]],
            @"arrow.uturn.backward",@selector(backMenu:));
    }
    [menu addItem:NSMenuItem.separatorItem];
    for (NSInteger k=0;k<4;k++) {
        PCPick *p=_model.slots[k];
        NSString *title=k==PCDuo ? [_model name:p] :
            [NSString stringWithFormat:@"%@   ·   %@",w[@"family"][k],[_model name:p]];
        NSMenuItem *m=row(title,nil,@selector(switchMenu:));
        NSImage *img=[[_model thumb:p] copy];
        img.size=NSMakeSize(23,23);
        m.image=img;
        m.tag=k;
        m.state=k==_model.live.kind ? NSControlStateValueOn : NSControlStateValueOff;
    }
    [menu addItem:NSMenuItem.separatorItem];
    row(_model.paused ? w[@"resume"] : w[@"pause"],
        _model.paused ? @"play.fill" : @"pause.fill",@selector(togglePauseMenu:));
    NSMenuItem *mute=row(w[@"mute"],@"speaker.slash",@selector(toggleMuteMenu:));
    mute.state=_model.muted ? NSControlStateValueOn : NSControlStateValueOff;
    [menu addItem:NSMenuItem.separatorItem];
#ifdef PAW_PACKS
    NSMenuItem *add=row([_model local:@"添加小伙伴…|新增小夥伴…|Add a companion…|仲間を追加…|친구 추가…"],
                        @"plus.circle",@selector(addCompanion:));
    add.enabled=!_studio.catalogBusy;
    row([_model local:@"打开伙伴目录|打開夥伴目錄|Open companion folder|仲間フォルダーを開く|친구 폴더 열기"],
        @"folder",@selector(openCompanions:));
    [menu addItem:NSMenuItem.separatorItem];
    NSString *application=_updates.appAvailable ?
        [_model local:@"主程序有更新…|主程式有更新…|App update available…|本体の更新あり…|앱 업데이트 가능…"] :
        [_model local:@"检查主程序更新…|檢查主程式更新…|Check for app updates…|本体の更新を確認…|앱 업데이트 확인…"];
    NSString *companions=_updates.available && _updates.companions ?
        [_model local:@"小伙伴有更新…|小夥伴有更新…|Companion updates available…|仲間の更新あり…|친구 업데이트 가능…"] :
        [_model local:@"检查伙伴更新…|檢查夥伴更新…|Check for companion updates…|仲間の更新を確認…|친구 업데이트 확인…"];
    row(application,@"arrow.down.circle",@selector(checkApp:)).enabled=!_updates.busy;
    row(companions,@"pawprint.circle",@selector(checkCompanions:)).enabled=!_updates.busy;
    [menu addItem:NSMenuItem.separatorItem];
#endif
    NSMenuItem *quit=[menu addItemWithTitle:w[@"quit"] action:@selector(terminate:) keyEquivalent:@"q"];
    quit.target=NSApp;
}
static BOOL showLayer(PCOverlay *window, ImagePlane plane, NSRect screen, double alpha) {
    NSRect r=NSMakeRect(NSMinX(screen)+plane.left,NSMaxY(screen)-plane.top-plane.height,plane.width,plane.height);
    if (![window.canvas paint:plane]) return NO;
    [window displayAt:r opacity:alpha];
    return YES;
}
- (void)frameFailed {
    [self hidePet];
    _studio.stage.picture=nil;
    if (_testing) [NSException raise:@"PawFrameError" format:@"invalid frame"];
    _model.paused=YES;
    [_timer invalidate]; _timer=nil;
    [self wakeOnMovement:NO];
    if (_monitor) { [NSEvent removeMonitor:_monitor]; _monitor=nil; }
    [self configureMenu];
}
- (void)drawAt:(CFTimeInterval)now {
    if (_suspended || _closing) return;
#ifdef PAW_PACKS
    if (_exchanging) return;
    if (!_testing) {
        [_home tick:now blocked:self.onStage || _menuOpen || _updates.panel.visible || _previewKey!=nil];
        if (_home.visible) return;
    }
#endif
    BOOL stage=self.onStage;
    if (!stage && _model.paused) return;
    if (stage!=_lastStage) {
        _lastStage=stage;
        [self resetInput];
        if (stage) [self hidePet];
    }
    PCPick *pick=stage ? _studio.draft : _model.live;
    NSPoint global=NSEvent.mouseLocation;
    BOOL fixed=pick.fixed && !stage;
    NSScreen *screen=stage ? _studio.window.screen : PCScreen(global,fixed ? pick.display : 0);
    if (!screen) return;
    uint32_t display=PCScreenID(screen);
    BOOL closeFollow=(pick.place==PCPlayful || pick.place==PCClassicFollow) && !_model.reduced;
    NSRect bounds=stage ? _studio.stage.bounds : (closeFollow ? screen.frame : screen.visibleFrame);
    if (NSWidth(bounds)<80 || NSHeight(bounds)<80) return;
    NSPoint p=stage ? [_studio.stage convertPoint:[_studio.window convertPointFromScreen:global] fromView:nil] :
        PCLocal(global,bounds);
    BOOL overUpdates=NO;
#ifdef PAW_PACKS
    overUpdates=[self overUpdates:global];
#endif
    BOOL menu=_menuOpen || overUpdates;
    BOOL inside=stage && NSPointInRect(p,bounds) && !_studio.window.attachedSheet && !overUpdates;
    if (_testing) {
        // Make regression pictures deterministic. Do not move the user's pointer.
        p=NSMakePoint(NSWidth(bounds)*.47,NSHeight(bounds)*.58);
        inside=NO;
    }
    NSUInteger down=_testing ? 0 : NSEvent.pressedMouseButtons & 7;
    NSUInteger edge=down & ~_down;
    if (!stage && edge && !menu) [self react:PCButtons(edge,NSEvent.modifierFlags) scroll:0];
    if ((edge&1) && (!stage || inside) && !menu) {
        _pressedAt=now;
        _origin=global;
    }
    if (!(down&1) || (stage && !inside) || menu) {
        _drag=NO; _pressedAt=0;
    } else if (_pressedAt>0 && hypot(global.x-_origin.x,global.y-_origin.y)>8)
        _drag=YES;
    BOOL buttonChanged=_down!=down;
    _down=down;
    BOOL moved=!NSEqualPoints(_cursor,p);
    if (_display!=display) { _reset=YES; _display=display; }
    BOOL urgent=_testing || _reset || moved || buttonChanged || _buttons || _wheel || _action || _drag;
    double dt=paw_host_tick(&_timeline,now,(int32_t)_rest,urgent);
    if (dt<=0) return;
    _cursor=p;
    Tick request={0};
    request.width=NSWidth(bounds); request.height=NSHeight(bounds);
    request.scale=screen.backingScaleFactor;
    request.x=p.x; request.y=p.y; request.delta=dt;
    request.pinX=pick.pinX*request.width; request.pinY=pick.pinY*request.height;
    request.kind=(int)pick.kind; request.model=(int)pick.model;
    request.size=(int)pick.size; request.spot=stage ? -1 : pick.spot;
    BOOL sample=!stage && !_testing && _model.findSpace && !_model.reduced && pick.place==PCSmart;
    if (sample) {
        if (now>=_nextFocus) {
            _foreground=NSWorkspace.sharedWorkspace.frontmostApplication.processIdentifier;
            _nextFocus=now+.25;
        }
        request.display=(int32_t)display;
        request.foreground=_foreground;
        request.left=(int)round(NSMinX(bounds)-NSMinX(screen.frame));
        request.top=(int)round(NSMaxY(screen.frame)-NSMaxY(bounds));
    }
    request.flags=(stage ? PCStage : 0) | (_reset ? PCReset : 0) | (inside ? PCInside : 0) |
        ((_drag && _model.yarn) ? PCGrab : 0) | (_model.play ? PCPlay : 0) |
        (_drag ? PCDrag : 0) | ((down&1) && !overUpdates ? PCHeld : 0) | (menu ? PCMenu : 0) |
        ((_model.reduced && !stage) ? PCReduce : 0) | ((int)_model.distance*PCDistance) |
        (sample ? PCSample : 0) | (_model.outline ? 0 : PCHideOutline);
    if (!stage && (pick.place==PCClassicFollow ||
        (pick.place==PCSmart && pick.kind==PCCat && _model.yarn && (down&1)))) {
        if (now>=_nextShape || _reset || _buttons || buttonChanged) {
            _nextShape=now+(moved ? .04 : .09);
            _pointerFlags=_testing ? 0 : CGCursorIsVisible() ?
                PCClassifyPointer(NSCursor.currentSystemCursor) : PCNoPointer;
        }
        if (!_testing && !NSPointInRect(global,screen.visibleFrame)) request.flags|=PCReservedArea;
        request.flags|=_pointerFlags | ((int)_model.pointerPolicy*PCPolicy) |
            (_model.keepClear ? 0 : PCAllowOverlap) | (_model.yarn ? PCYarnEnabled : 0);
    }
#ifdef PAW_PACKS
    if (stage && _studio.tab==3) request.flags|=1<<25;
#endif
    if (pick.group) {
        NSDictionary *saved=stage ? _studio.draftOutfits : _model.outfits;
#ifdef PAW_PACKS
        // The bridge has one custom-look flag for all five actors. Supply
        // defaults for the other four if just one ball has a custom outfit.
        static NSString *const slots[]={@"281",@"282",@"283",@"284",@"285"};
        BOOL custom=NO;
        for (NSUInteger j=0;saved.count && j<5;j++) if (saved[slots[j]]) { custom=YES; break; }
        for (NSUInteger j=0;custom && j<5;j++) {
            NSString *key=slots[j];
            NSArray<NSNumber *> *look=saved[key] ?: _model.data[@"styles"][key][@"look"];
#else
        for (NSUInteger j=0;saved.count && j<5;j++) {
            NSArray<NSNumber *> *look=saved[@(256+25+j).stringValue];
#endif
            if (look.count!=13) continue;
            request.flags|=PCHasLook;
            for (NSUInteger i=0;i<13;i++) request.look[13*j+i]=look[i].intValue;
        }
    } else {
        NSArray<NSNumber *> *look=stage ? [_studio previewAppearance] : [_model appearance:pick];
        if (look.count==13) {
            request.flags|=PCHasLook;
            for (NSUInteger i=0;i<13;i++) request.look[i]=look[i].intValue;
        }
    }
    request.buttons=(int)_buttons; request.scroll=(int)_wheel; request.action=(int)_action;
    request.toy=pick.kind==PCCat ? (int)_model.toy : 0;
    request.volume=(int)[_model gain:pick.kind];
    _reset=NO; _buttons=_wheel=_action=0;
    DisplayFrame f={0};
    if (paw_host_render(_next,&request,&f)!=0 || (!stage && pick.kind==PCDuo && !f.back.pixels)) {
        [self frameFailed]; return;
    }
    _frames++;
    _rest=(moved || _drag || inside) ? 0 : f.rest;
    [self wakeOnMovement:_monitor && _rest>0 && !_model.reduced];
    _model.samples=f.samples;_model.sampleState=f.sampleState;_model.sampleTenths=f.sampleTenths;
    NSInteger soundRole=(pick.kind<<16)|pick.model;
    if (_soundRole!=soundRole) {
        [_sound stop];
        _soundRole=soundRole;
    }
    [_sound playFrame:&f gain:request.volume];
    if (!stage && f.alpha<=0) {
        if (_pet.visible || _rear.visible || _accessory.visible) [self hidePet];
        return;
    }
    // The rendered pet already carries its own toy. Restore the selected
    // pointer accessory when the drag ends.
    NSInteger toy=f.holding ? 0 : request.toy;
    NSImage *image=toy>0 ? [_model toyImage:toy] : nil;
    BOOL trail=(toy==1 && _model.trail && (stage || !_model.reduced));
    NSPoint offset=toy==1 ? NSMakePoint(6,7) : NSMakePoint(16,17);
    if (stage) {
        PCCanvas *v=_studio.stage;
        v.toy=inside ? image : nil;
        v.showTrail=trail;
        v.cursor=NSMakePoint(p.x+offset.x,p.y+offset.y);
        if (![v paint:f.front]) [self frameFailed];
        return;
    }
    if (f.back.pixels) {
        if (!showLayer(_rear,f.back,bounds,f.alpha)) { [self frameFailed]; return; }
    } else if (_rear.visible) {
        [_rear orderOut:nil]; _rear.canvas.picture=nil;
    }
    if (!showLayer(_pet,f.front,bounds,f.alpha)) { [self frameFailed]; return; }
    if (!image || menu) {
        if (_accessory.visible) [_accessory orderOut:nil];
        _accessory.canvas.toy=nil;
        return;
    }
    PCCanvas *v=_accessory.canvas;
    CGFloat side=trail ? 216:40;
    NSRect toyFrame=NSMakeRect(round(global.x+offset.x-side*.5),round(global.y-offset.y-side*.5),side,side);
    [v shiftTrail:NSMakePoint(NSMinX(_accessory.frame)-NSMinX(toyFrame),NSMaxY(toyFrame)-NSMaxY(_accessory.frame))];
    v.toy=image; v.showTrail=trail;
    v.cursor=NSMakePoint(side*.5,side*.5);
    [_accessory displayAt:toyFrame opacity:f.alpha];
}

- (BOOL)verifyScheduling {
    if (!_testing || !_manualTest || _model.paused || self.onStage || _suspended) return NO;
    // Dispatch directly to this test delegate. Never put sleep notifications
    // on the system notification center or install a global input monitor.
    void (^notify)(NSNotificationName)=^(NSNotificationName name){
        [self powerChanged:[NSNotification notificationWithName:name object:nil]];
    };
    _manualTest=NO;
    [self timer];
    BOOL ok=_timer.valid;
    notify(NSWorkspaceScreensDidSleepNotification);
    notify(NSWorkspaceWillSleepNotification);
    notify(NSWorkspaceSessionDidResignActiveNotification);
    NSInteger before=_frames;
    [self drawAt:CACurrentMediaTime()];
    ok=ok && !_timer && !_monitor && !_motion && _frames==before &&
        !_pet.visible && !_rear.visible && !_accessory.visible && !_pet.canvas.picture && !_rear.canvas.picture;
    notify(NSWorkspaceDidWakeNotification);
    notify(NSWorkspaceScreensDidWakeNotification);
    ok=ok && !_timer;
    notify(NSWorkspaceSessionDidBecomeActiveNotification);
    ok=ok && _timer.valid && !_suspended && _reset && !_timeline.initialized;
    _model.paused=YES;
    [self timer];
    ok=ok && !_timer;
    _model.paused=NO;
    [self timer];
    ok=ok && _timer.valid;
    [_timer invalidate]; _timer=nil;
    _manualTest=YES;
    return ok;
}
- (void)finishTest:(int)result {
    _result=result;
    [self cleanUp];
    [NSApp stop:nil];
    [NSApp postEvent:[NSEvent otherEventWithType:NSEventTypeApplicationDefined
        location:NSZeroPoint modifierFlags:0 timestamp:0 windowNumber:0 context:nil
        subtype:0 data1:0 data2:0] atStart:NO];
}
@end

__attribute__((visibility("default")))
int PawLaunch(PawTick next, int tickSize, int frameSize, int smoke
#ifdef PAW_PACKS
              , PawPacks packs, PawUpdate update, StudioCallback studioCall
#endif
              ) {
    @autoreleasepool {
        if (!next || tickSize!=sizeof(Tick) || frameSize!=sizeof(DisplayFrame) || !NSThread.isMainThread) {
            fprintf(stderr,"AppKit thread or native frame ABI mismatch (%d/%zu, %d/%zu)\n",
                tickSize,sizeof(Tick),frameSize,sizeof(DisplayFrame));
            return 2;
        }
        [NSApplication sharedApplication];
        [NSApp setActivationPolicy:NSApplicationActivationPolicyAccessory];
        PCApp *delegate=[PCApp new];
#ifdef PAW_PACKS
        if (!packs || !studioCall) return 2;
        delegate.studioCall=studioCall;
        delegate.packs=packs;
        delegate.update=smoke ? NULL : update;
#endif
        delegate.next=next;
        delegate.testing=smoke!=0;
        delegate.result=smoke ? 5 : 0;
        NSApp.delegate=delegate;
        [NSApp run];
        [delegate cleanUp];
        NSApp.delegate=nil;
        return delegate.result;
    }
}
