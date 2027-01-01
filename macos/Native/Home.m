#import "App.h"
#ifdef PAW_PACKS
#include <float.h>
#import <UniformTypeIdentifiers/UniformTypeIdentifiers.h>
#import <Carbon/Carbon.h>

// NSWindow keeps the real field editor, input method, copy/paste and file
// picker. The same premultiplied scene as GTK supplies everything else.
@interface PCBookWindow : NSWindow
@end
@implementation PCBookWindow
- (BOOL)canBecomeKeyWindow { return YES; }
- (BOOL)canBecomeMainWindow { return YES; }
@end

@interface PCBookCanvas : PCCanvas
@property (nonatomic, weak) PCHome *home;
@property (nonatomic) BOOL gift;
@property (nonatomic) int pointerStyle;
@end
@interface PCHome ()
- (void)pointer:(NSEvent *)event action:(int)action canvas:(PCBookCanvas *)canvas;
- (BOOL)key:(int)key flags:(NSEventModifierFlags)flags repeat:(BOOL)repeat;
- (void)frame;
- (void)edit:(const StudioIO *)io;
- (void)hideGift;
- (void)send:(int)op;
- (BOOL)call:(int)op state:(StudioIO *)io event:(NSEvent *)event;
@end

static int pcModifiers(NSEventModifierFlags flags) {
    return ((flags&(NSEventModifierFlagCommand|NSEventModifierFlagControl))?StudioControl:0) |
        ((flags&NSEventModifierFlagShift)?StudioShift:0) |
        ((flags&NSEventModifierFlagOption)?StudioAlt:0);
}
static int pcKey(NSEvent *event) {
    NSString *text=event.charactersIgnoringModifiers.uppercaseString;
    unichar c=text.length ? [text characterAtIndex:0] : 0;
    switch (c) {
        case NSBackspaceCharacter:case NSDeleteCharacter:return 8;
        case NSTabCharacter:case NSBackTabCharacter:return 9;
        case NSCarriageReturnCharacter:case NSEnterCharacter:return 13;
        case 27:return 27;
        case ' ':return 32;
        case NSPageUpFunctionKey:return 33;case NSPageDownFunctionKey:return 34;
        case NSEndFunctionKey:return 35;case NSHomeFunctionKey:return 36;
        case NSLeftArrowFunctionKey:return 37;case NSUpArrowFunctionKey:return 38;
        case NSRightArrowFunctionKey:return 39;case NSDownArrowFunctionKey:return 40;
        case NSF2FunctionKey:return 113;case '/':case '?':return 191;
        default:return (c>='0'&&c<='9')||(c>='A'&&c<='Z') ? c : 0;
    }
}
static NSCursor *pcCursor(int code){
    switch (code) {
        case 1:return NSCursor.pointingHandCursor;
        case 2:return NSCursor.resizeLeftRightCursor;
        case 3:return NSCursor.openHandCursor;
        case 4:return NSCursor.IBeamCursor;
        default:return NSCursor.arrowCursor;
    }
}
@implementation PCBookCanvas {
    NSTrackingArea *_area;
}
- (BOOL)acceptsFirstResponder { return !_gift; }
- (BOOL)acceptsFirstMouse:(NSEvent *)event { return YES; }
- (void)updateTrackingAreas {
    [super updateTrackingAreas];
    if (_area) [self removeTrackingArea:_area];
    _area=[[NSTrackingArea alloc] initWithRect:NSZeroRect
        options:NSTrackingInVisibleRect|NSTrackingMouseEnteredAndExited|NSTrackingMouseMoved|
          NSTrackingActiveAlways|NSTrackingEnabledDuringMouseDrag
        owner:self userInfo:nil];
    [self addTrackingArea:_area];
}
- (void)resetCursorRects { [self addCursorRect:self.visibleRect cursor:pcCursor(_pointerStyle)]; }
- (void)setPointerStyle:(int)style {
    if (style==_pointerStyle) return;
    _pointerStyle=style;
    [self.window invalidateCursorRectsForView:self];
}
- (void)mouseEntered:(NSEvent *)e { [_home pointer:e action:1 canvas:self]; }
- (void)mouseMoved:(NSEvent *)e { [_home pointer:e action:1 canvas:self]; }
- (void)mouseDragged:(NSEvent *)e { [_home pointer:e action:1 canvas:self]; }
- (void)mouseDown:(NSEvent *)e { [_home pointer:e action:2 canvas:self]; }
- (void)mouseUp:(NSEvent *)e { [_home pointer:e action:3 canvas:self]; }
- (void)mouseExited:(NSEvent *)e { [_home pointer:e action:4 canvas:self]; }
- (void)scrollWheel:(NSEvent *)e { [_home pointer:e action:5 canvas:self]; }
- (void)keyDown:(NSEvent *)e {
    int code=pcKey(e);
    if (!code||![_home key:code flags:e.modifierFlags repeat:e.isARepeat]) [super keyDown:e];
}
- (BOOL)performKeyEquivalent:(NSEvent *)e {
    int code=pcKey(e);
    if (e.type==NSEventTypeKeyDown && (e.modifierFlags&NSEventModifierFlagCommand) &&
        self.window.firstResponder==self && code && [_home key:code flags:e.modifierFlags repeat:e.isARepeat])return YES;
    return [super performKeyEquivalent:e];
}
@end
static ImagePlane pcFrame(const StudioIO *io) {
    int scale=MAX(1,io->scale);
    return (ImagePlane){io->pixels,0,0,io->pixel_width/(double)scale,io->pixel_height/(double)scale,
        io->pixel_width,io->pixel_height,io->stride};
}

@implementation PCHome {
    __weak PCApp *_app;
    StudioCallback _bridge;
    PCBookCanvas *_canvas,*_dropCanvas;
    NSTextField *_edit;
    NSPanel *_drop;
    CFTimeInterval _next,_pulse,_prefs;
    PCWheel _wheel;
    int _max,_scale;
    BOOL _changing,_ack,_closing;
}
- (instancetype)initWithApp:(PCApp *)app bridge:(StudioCallback)call {
    self=[super init];
    if(self){ _app=app;_bridge=call;_scale=1; }
    return self;
}
- (void)build {
    if (_window) return;
    NSScreen *screen=PCScreen(NSEvent.mouseLocation,0) ?: NSScreen.mainScreen;
    NSRect r=screen.visibleFrame;
    CGFloat unit=MAX(120,MIN(360,floor(MIN((r.size.width-24)/3,(r.size.height-36)/2))));
    r=NSMakeRect(NSMidX(r)-1.5*unit,NSMidY(r)-unit,3*unit,2*unit);
    _window=[[PCBookWindow alloc] initWithContentRect:r styleMask:NSWindowStyleMaskBorderless
                        backing:NSBackingStoreBuffered defer:NO];
    _window.title=@"PawCursor Studio";
    _window.releasedWhenClosed=NO;
    _window.acceptsMouseMovedEvents=YES;_window.hasShadow=YES;
    _window.backgroundColor=[NSColor colorWithSRGBRed:1 green:.985 blue:.945 alpha:1];
    _window.delegate=self;
    _canvas=[[PCBookCanvas alloc] initWithFrame:NSMakeRect(0,0,3*unit,2*unit)];
    _canvas.home=self;
    _window.contentView=_canvas;
    _edit=[[NSTextField alloc] initWithFrame:NSZeroRect];
    _edit.delegate=self;_edit.bordered=NO;_edit.bezeled=NO;
    _edit.focusRingType=NSFocusRingTypeNone;
    _edit.drawsBackground=YES;_edit.backgroundColor=NSColor.whiteColor;
    _edit.textColor=[NSColor colorWithSRGBRed:.19 green:.18 blue:.22 alpha:1];
    _edit.usesSingleLineMode=YES;_edit.hidden=YES;
    _edit.font=[NSFont systemFontOfSize:MAX(11,14*unit/360.)];
    [_canvas addSubview:_edit];
}
- (void)fill:(StudioIO *)io {
    PCModel *model=_app.model;
    io->size=sizeof(*io);
    io->kind=(int)model.live.kind;io->id=(int)model.live.model;
    io->width=(int)_canvas.bounds.size.width;io->height=(int)_canvas.bounds.size.height;
    io->scale=_scale;
    io->flags=(model.paused?StudioPaused:0)|(model.muted?StudioMuted:0)|
        (model.reduced?StudioReduced:0)|(model.outline?0:StudioHideEdge)|
        (model.automaticUpdates?StudioAutomatic:0);
    io->volume=model.levels[model.live.kind].intValue;
    io->source=(int)model.updateSource;
    io->region=[[NSLocale.currentLocale objectForKey:NSLocaleCountryCode] isEqual:@"CN"]?1:2;
}
- (void)send:(int)op {
    StudioIO io={0};[self fill:&io];
    [self call:op state:&io event:nil];
}
- (void)invalidateFrame {
    _next=0;
    [_app wakeFrame];
}
- (BOOL)canAnimate {
    // Always service explicit input, including close requests. Leave a
    // covered window's last frame intact until AppKit exposes it again.
    return !_next || (_window.occlusionState&NSWindowOcclusionStateVisible) || _app.testing;
}
- (CFTimeInterval)nextWake {
    if (_failed) return DBL_MAX;
    if (_visible) return self.canAnimate ? fmin(_next,_pulse) : _pulse;
    // Ambient checks ride the next desktop tick. Only a live delivery
    // should bring that tick forward when the pet is asleep.
    return _drop.visible ? _pulse : DBL_MAX;
}
- (void)photo:(NSString *)name {
    NSSavePanel *save=NSSavePanel.savePanel;
    save.allowedContentTypes=@[UTTypePNG];
    save.nameFieldStringValue=name ?: @"PawCursor.png";
    __weak PCHome *weak=self;
    [save beginSheetModalForWindow:_window completionHandler:^(NSModalResponse result){
        PCHome *s=weak;
        if (!s.visible) return;
        StudioIO io={0};[s fill:&io];
        NSString *path=result==NSModalResponseOK?save.URL.path:nil;
        if (path && ![path getCString:io.text maxLength:sizeof(io.text) encoding:NSUTF8StringEncoding])
            io.text[0]=0;
        [s call:StudioPhoto state:&io event:nil];
        [s invalidateFrame];
    }];
}
- (BOOL)sendStock {
    StudioIO stock={0};[self fill:&stock];stock.id=-1;
    if (![self call:StudioStock state:&stock event:nil])return NO;
    PCModel *m=_app.model;
    for (NSString *key in m.outfits){
        NSNumber *index=[key hasPrefix:@"@"] ? m.catalog.ids[[key substringFromIndex:1]] : @(key.integerValue);
        NSArray<NSNumber *> *v=m.outfits[key];
        if (!index || v.count!=13)continue;
        stock.id=index.intValue;
        int32_t look[13];
        for (int k=0;k<13;k++)look[k]=v[k].intValue;
        memcpy(stock.text,look,sizeof(look));
        if (![self call:StudioStock state:&stock event:nil])return NO;
    }
    return YES;
}
- (BOOL)call:(int)op state:(StudioIO *)io event:(NSEvent *)event {
    if (!_bridge || _failed || _closing) return NO;
    BOOL valid=_bridge(op,io)==0;
    if (valid && (op==StudioFrame || op==StudioOpen || op==StudioResume) &&
        io->pixels && (io->dirty || !_canvas.picture)) {
        // Commands below may re-enter the bridge or park this window.
        // Finish borrowing the scene before dispatching any of them.
        valid=[_canvas paint:pcFrame(io)];
        io->pixels=NULL;
        if (valid) [self edit:io];
    }
    if (!valid) {
        if (op==StudioPulse||op==StudioRotate){[self hideGift];_pulse=CACurrentMediaTime()+5;return NO;}
        NSLog(@"PawCursor Studio request %d failed",op);
        _failed=YES;
        if (_visible){[self close];[_app openEditor];}
        return NO;
    }
    int c=io->commands;
    if (!c) return YES;
    if ((c&StudioMove)&&event) [_window performWindowDragWithEvent:event];
    if (c&StudioSavePhoto) [self photo:[NSString stringWithUTF8String:io->text]];
    if (c&StudioShow){ [self hideGift]; [_app open]; return YES; }
    PCModel *model=_app.model;
    if (c&StudioRotationReady)return [self sendStock]&&[self call:StudioRotate state:io event:nil];
    if (c&StudioApply) {
        NSInteger k=io->kind;
        if (k<0||(NSUInteger)k>=model.slots.count)return NO;
        PCPick *pick=[model.slots[k] copy];
        NSInteger index=io->id-(k==PCBalls?25:k==PCBubu&&io->id>=4?2:0);
        if (index<0||(NSUInteger)index>=[model names:k].count)return NO;
        [model choose:index forPick:pick];
        if (pick.model!=io->id)return NO;
        [model select:pick];model.paused=NO;[model save];
        if (op==StudioRotate){[_app homeClosed];return YES;}
    }
    if (c&StudioClose){[self close];[_app homeClosed];return YES;}
    if (c&StudioOutline)model.outline=!model.outline;
    if (c&StudioMotion)model.reduced=!model.reduced;
    if (c&StudioSaveUpdate)[_app.updates configureAutomatic:(io->flags&StudioAutomatic)!=0 source:io->source];
    if (c&(StudioOutline|StudioMotion|StudioSaveUpdate))[_app changed];
    if (c&StudioAppUpdate)[_app.updates checkCompanions:NO];
    if (c&StudioPetUpdate)[_app.updates checkCompanions:YES];
    if (c&StudioSettings){[_app openEditor];[_app.studio page:3];}
    return YES;
}
- (void)open {
    if (_visible){
        if (!NSApp.active) [NSApp activate];
        [_window makeKeyAndOrderFront:nil];
        return;
    }
    [self hideGift];[self build];
    BOOL resume=_parked;
    _visible=YES;_parked=NO;
    _wheel=(PCWheel){0};
    _scale=_window.backingScaleFactor>1 ? 2:1;
    StudioIO io={0};[self fill:&io];
    if (![self sendStock])return;
    if (![self call:resume?StudioResume:StudioOpen state:&io event:nil]||!_visible)return;
    if (!NSApp.active) [NSApp activate];
    [_window makeKeyAndOrderFront:nil];[_window makeFirstResponder:_canvas];
    _next=0;[self frame];
}
- (void)close {
    if (_closing)return;
    _closing=YES;
    [self hideGift];
    if (_visible||_parked){
        _visible=_parked=NO;
        [_window orderOut:nil];_canvas.picture=nil;
        _edit.hidden=YES;
        StudioIO io={0};io.size=sizeof(io);
        _bridge(StudioDispose,&io);
        [_app.sound stop];
    }
    _closing=NO;
}
- (void)requestClose {
    if (_visible && !_window.attachedSheet){[self send:StudioClosing];[self invalidateFrame];}
}
- (void)park {
    if (!_visible)return;
    [self send:StudioPark];
    if (!_visible)return;
    _visible=NO;_parked=YES;
    [_window orderOut:nil];_canvas.picture=nil;_edit.hidden=YES;
    [_app.sound stop];
}
- (void)suspend {
    [self hideGift];[self send:StudioSuspend];_pulse=0;
    _wheel=(PCWheel){0};
}
- (void)sync {if (_visible){[self send:StudioSync];[self invalidateFrame];}}
- (BOOL)windowShouldClose:(NSWindow *)window { [self requestClose];return NO; }
- (void)windowDidBecomeKey:(NSNotification *)n {
    if (!_visible)return;
    [self sync];
    StudioIO io={0};[self fill:&io];io.action=1;
    [self call:StudioFocus state:&io event:nil];
}
- (void)windowDidResignKey:(NSNotification *)n {
    if (_visible)[self send:StudioFocus];
}
- (void)windowDidChangeBackingProperties:(NSNotification *)n { [self invalidateFrame]; }
- (void)windowDidChangeOcclusionState:(NSNotification *)n {
    if (_visible && (_window.occlusionState&NSWindowOcclusionStateVisible)) [self invalidateFrame];
}
- (void)pointer:(NSEvent *)event action:(int)action canvas:(PCBookCanvas *)canvas {
    if (canvas.gift ? _drop.ignoresMouseEvents : !_visible)return;
    NSPoint p=[canvas convertPoint:event.locationInWindow fromView:nil];
    StudioIO io={0};[self fill:&io];
    io.x=(int)p.x;io.y=(int)p.y;io.action=action;
    io.mods=pcModifiers(event.modifierFlags);
    if (action==5){
        if (canvas.gift)return;
        io.delta=PCScrollEvent(&_wheel,event);
        if (!io.delta)return;
    }
    [self call:canvas.gift?StudioDropInput:StudioPointer state:&io event:event];
    if (canvas.gift)_pulse=0;
    [self invalidateFrame];
}
- (BOOL)key:(int)key flags:(NSEventModifierFlags)flags repeat:(BOOL)repeat {
    if (!_visible)return NO;
    StudioIO io={0};[self fill:&io];io.key=key;io.mods=pcModifiers(flags);io.action=repeat;
    [self invalidateFrame];
    return [self call:StudioKey state:&io event:nil] && io.accepts_input;
}
- (BOOL)control:(NSControl *)control textView:(NSTextView *)view doCommandBySelector:(SEL)selector {
    if (view.hasMarkedText)return NO;
    int code=selector==@selector(insertNewline:)?13:selector==@selector(cancelOperation:)?27:
        selector==@selector(insertTab:)?9:0;
    return code&&[self key:code flags:0 repeat:NO];
}
- (void)controlTextDidChange:(NSNotification *)note {
    if (!_visible||_changing||[(NSTextView *)_edit.currentEditor hasMarkedText])return;
    _changing=YES;
    NSString *text=_edit.stringValue;
    if (_max>0 && text.length>(NSUInteger)_max) {
        NSUInteger n=_max;
        if (CFStringIsSurrogateHighCharacter([text characterAtIndex:n-1]))n--;
        text=[text substringToIndex:n];_edit.stringValue=text;
    }
    StudioIO io={0};[self fill:&io];
    if ([text getCString:io.text maxLength:sizeof(io.text) encoding:NSUTF8StringEncoding])
        [self call:StudioText state:&io event:nil];
    _changing=NO;[self invalidateFrame];
}
- (void)edit:(const StudioIO *)io {
    if (io->edit_max<=0){
        if (!_edit.hidden){_edit.hidden=YES;[_window makeFirstResponder:_canvas];}
        return;
    }
    _changing=YES;
    _max=io->edit_max;
    _edit.frame=NSMakeRect(io->edit_x,io->edit_y,io->edit_width,io->edit_height);
    NSString *text=[NSString stringWithUTF8String:io->text] ?: @"";
    if (![(NSTextView *)_edit.currentEditor hasMarkedText] && ![_edit.stringValue isEqual:text])_edit.stringValue=text;
    if (_edit.hidden){
        _edit.hidden=NO;
        [_window makeFirstResponder:_edit];
        if (!io->select_all)[(NSTextView *)_edit.currentEditor setSelectedRange:NSMakeRange(text.length,0)];
    }
    if (io->select_all)[_edit selectText:nil];
    _changing=NO;
}
- (void)frame {
    if (!_visible||_failed)return;
    CFTimeInterval start=CACurrentMediaTime();
    _scale=_window.backingScaleFactor>1?2:1;
    StudioIO io={0};[self fill:&io];
    if (![self call:StudioFrame state:&io event:nil]||!_visible)return;
    _canvas.pointerStyle=io.cursor;
    _next=start+fmax(1./60,io.next_ms*.001);
    for (int i=0;i<3;i++){
        io.action=i;
        if (_bridge(StudioSound,&io)==0 && io.audio_flags){
            DisplayFrame f={0};f.sounds=io.audio_flags;f.wav=io.audio;f.wavLength=io.audio_length;
            [_app.sound playFrame:&f gain:_app.model.muted||_app.model.paused ? 0:100];
        }
    }
}
- (void)hideGift {
    if (_drop.visible)[_drop orderOut:nil];
    _dropCanvas.picture=nil;_ack=NO;
}
- (void)gift:(const StudioIO *)io bounds:(NSRect)bounds {
    if (!io->pixels){[self hideGift];return;}
    if (!_drop){
        _drop=[[NSPanel alloc] initWithContentRect:NSMakeRect(0,0,268,110)
            styleMask:NSWindowStyleMaskBorderless|NSWindowStyleMaskNonactivatingPanel
            backing:NSBackingStoreBuffered defer:NO];
        _drop.title=@"PawCursor · 陪伴卡包";
        _drop.opaque=NO;_drop.backgroundColor=NSColor.clearColor;
        _drop.hasShadow=NO;_drop.hidesOnDeactivate=NO;
        _drop.becomesKeyOnlyIfNeeded=YES;_drop.acceptsMouseMovedEvents=YES;
        _drop.excludedFromWindowsMenu=YES;_drop.releasedWhenClosed=NO;
        _drop.level=_app.pet.level+2;
        _drop.animationBehavior=NSWindowAnimationBehaviorNone;
        _drop.collectionBehavior=NSWindowCollectionBehaviorCanJoinAllSpaces|
            NSWindowCollectionBehaviorIgnoresCycle|NSWindowCollectionBehaviorStationary;
        _dropCanvas=[[PCBookCanvas alloc] initWithFrame:NSMakeRect(0,0,268,110)];
        _dropCanvas.home=self;_dropCanvas.gift=YES;
        _drop.contentView=_dropCanvas;
    }
    ImagePlane p=pcFrame(io);
    if ((io->dirty||!_dropCanvas.picture) && ![_dropCanvas paint:p]) {
        [self hideGift];[self send:StudioFailed];return;
    }
    NSRect r=NSMakeRect(NSMinX(bounds)+io->draw_x,NSMaxY(bounds)-io->draw_y-p.height,p.width,p.height);
    if (!NSEqualRects(_drop.frame,r))[_drop setFrame:r display:NO];
    _dropCanvas.pointerStyle=io->cursor;
    _drop.ignoresMouseEvents=!io->accepts_input;
    if (fabs(_drop.alphaValue-io->alpha)>.002) _drop.alphaValue=io->alpha;
    if (!_drop.visible)[_drop orderFrontRegardless];
    if (io->accepts_input&&_drop.visible&&_dropCanvas.picture&&!_ack){
        _ack=YES;[self send:StudioLanded];
    }
}
- (void)tick:(CFTimeInterval)now blocked:(BOOL)blocked {
    if (_failed)return;
    if (_visible&&now>=_prefs){[self send:StudioSync];_prefs=now+1;}
    if (_visible&&now>=_next&&self.canAnimate)[self frame];
    if (now<_pulse)return;
    _pulse=now+.25;
    StudioIO io={0};[self fill:&io];
    double idle=CGEventSourceSecondsSinceLastEventType(kCGEventSourceStateCombinedSessionState,kCGAnyInputEventType);
    io.idle=isfinite(idle) ? (int)fmin(3600000,1000*idle) : -1;
    if (_visible||_parked||blocked||!_app.pet.visible||_app.pet.alphaValue<=0) {
        // The ledger still needs idle time. Screen geometry, pointer
        // classification and delivery are unnecessary with Studio open.
        io.flags|=StudioBlocked;
        [self call:StudioPulse state:&io event:nil];
        if (_drop.visible) [self hideGift];
        return;
    }
    NSPoint point=NSEvent.mouseLocation;
    NSScreen *screen=PCScreen(point,0);
    if (!screen){[self hideGift];return;}
    NSRect bounds=screen.visibleFrame;
    NSPoint local=PCLocal(point,bounds);
    io.scale=screen.backingScaleFactor>1?2:1;
    io.x=(int)local.x;io.y=(int)local.y;
    io.width=(int)NSWidth(bounds);io.height=(int)NSHeight(bounds);io.screen=(int)PCScreenID(screen);
    if (!CGCursorIsVisible())io.flags|=StudioHidden;
    if (NSEvent.pressedMouseButtons || (!(_drop.visible)&&
        (PCClassifyPointer(NSCursor.currentSystemCursor)&(PCTextCursor|PCPrecision))))io.flags|=StudioBusy;
    if (NSApp.currentSystemPresentationOptions&NSApplicationPresentationFullScreen)io.flags|=StudioFullScreen;
    NSRect pet=_app.pet.frame;
    io.pet_x=(int)(NSMinX(pet)-NSMinX(bounds)+.25*NSWidth(pet));
    io.pet_y=(int)(NSMaxY(bounds)-NSMaxY(pet)+.22*NSHeight(pet));
    io.pet_width=(int)(.5*NSWidth(pet));io.pet_height=(int)(.58*NSHeight(pet));
    if (![self call:StudioPulse state:&io event:nil])return;
    if (io.pixels)_pulse=now+fmax(1./60,io.next_ms*.001);
    [self gift:&io bounds:bounds];
}
- (BOOL)verify {
    if (!_app.testing)return NO;
    // A real non-activating delivery panel, using only the temporary test ledger.
    StudioIO packet={0};[self fill:&packet];
    packet.width=1024;packet.height=680;packet.x=405;packet.y=290;
    packet.flags=StudioReduced;packet.scale=2;packet.idle=1200;
    if (![self call:StudioPulse state:&packet event:nil]||!packet.pixels||!packet.accepts_input)return NO;
    [self gift:&packet bounds:NSScreen.mainScreen.visibleFrame];
    BOOL delivered=_ack&&_drop.visible&&!_drop.isKeyWindow&&!_drop.ignoresMouseEvents&&
        _dropCanvas.picture.valid&&PCSnapshot(_dropCanvas,@"album-delivery.png");
    [self hideGift];
    if (!delivered||_drop.visible)return NO;
    [self open];[self frame];
    if (!_visible||!_canvas.picture.valid||!_window.visible)return NO;
    BOOL ok=PCSnapshot(_canvas,@"album-home.png");
    StudioIO io={0};[self fill:&io];io.action=1;io.x=400;io.y=235;
    ok=ok&&[self call:StudioPointer state:&io event:nil];
    [self key:9 flags:0 repeat:NO];[self frame];
    [self park];
    ok=ok&&_parked&&!_visible&&!_canvas.picture;
    [self open];
    ok=ok&&_visible&&!_parked&&_canvas.picture.valid;
    [self close];
    return ok&&!_visible&&!_canvas.picture;
}
@end
#endif
