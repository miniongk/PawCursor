#import "App.h"
#import "Controls.h"
#include <mach/mach.h>
#include <sys/resource.h>

static void check(BOOL valid, NSString *message) {
    if (!valid) [NSException raise:@"PawSmokeCheck" format:@"%@",message];
}

static void checkDeferredPicture(NSImage *picture, BOOL red) {
    // A bitmap rep made from a CGImage need not expose the provider's
    // channel order to colorAtX:y:. Render into an explicit sRGB BGRA
    // target to test the same Core Graphics interpretation as the window.
    CGImageRef image=CGImageRetain([picture CGImageForProposedRect:NULL context:nil hints:nil]);
    check(image!=NULL,@"delayed provider image");
    size_t width=CGImageGetWidth(image), height=CGImageGetHeight(image);
    CFDataRef data=CGDataProviderCopyData(CGImageGetDataProvider(image));
    check(data && CFDataGetLength(data)>=4,@"delayed provider bytes");
    uint32_t raw=0, pixels[4]={0xffffffff,0xffffffff,0xffffffff,0xffffffff};
    memcpy(&raw,CFDataGetBytePtr(data),sizeof(raw));
    CFRelease(data);
    CGColorSpaceRef colors=CGColorSpaceCreateWithName(kCGColorSpaceSRGB);
    CGContextRef ctx=CGBitmapContextCreate(pixels,2,2,8,8,colors,
        kCGBitmapByteOrder32Little | (CGBitmapInfo)kCGImageAlphaPremultipliedFirst);
    CGColorSpaceRelease(colors);
    check(ctx!=NULL,@"delayed picture target");
    CGContextSetBlendMode(ctx,kCGBlendModeCopy);
    CGContextSetInterpolationQuality(ctx,kCGInterpolationNone);
    CGContextDrawImage(ctx,CGRectMake(0,0,2,2),image);
    CGContextRelease(ctx);
    CGImageRelease(image);
    for (int i=0;i<4;i++) {
        uint32_t p=pixels[i];
        BOOL valid=red ? (p>>24)>242 && ((p>>16)&255)>242 && ((p>>8)&255)<13 && (p&255)<13 : p==0;
        if (!valid) [NSException raise:@"PawSmokeCheck"
            format:@"Deferred %@ picture %zux%zu, provider %08x, pixel %d = %08x",
                red ? @"red" : @"transparent",width,height,raw,i,p];
    }
}

static void testHost(void) {
    PawTimeline timeline={0};
    check(paw_host_tick(&timeline,100,0,0)>0 &&
        paw_host_wait_us(&timeline,100,0)==16667 && paw_host_wait_us(&timeline,100,1)==33334 &&
        paw_host_wait_us(&timeline,100,2)==60000,@"active, calm and sleeping deadlines");
    check(!paw_host_tick(&timeline,100.005,2,0) && paw_host_tick(&timeline,100.005,2,1)>0 &&
        paw_host_tick(&timeline,120,0,0)<=.06,@"input interrupts rest and resume cannot replay a backlog");
    check(PCScrollDelta(NULL,1,0,NO,NO,0)==-120 && PCScrollDelta(NULL,0,-1,YES,NO,0)==120 &&
        !PCScrollDelta(NULL,0,2,YES,YES,0) && !PCScrollDelta(NULL,0,NAN,NO,NO,0),
        @"pet scroll axes, direction and momentum");
    PCWheel wheel={0};
    int total=0;
    for (int i=0;i<320;i++) total+=PCScrollDelta(&wheel,0,.125,YES,i>120,i*.005);
    check(total==120 && PCScrollDelta(&wheel,-1,0,NO,NO,2)==-120,@"fractional Studio scroll and detents");
    check(!PCScrollDelta(&wheel,0,.25,YES,NO,3) && !PCScrollDelta(&wheel,0,-.25,YES,NO,3.1) &&
        !PCScrollDelta(&wheel,0,-.25,YES,NO,4),@"wheel direction and gesture boundaries");

    NSImage *first=nil, *replacement=nil;
    @autoreleasepool {
        uint32_t pixels[]={0xffff0000,0xffff0000,0,0xffff0000,0xffff0000,0};
        ImagePlane p={pixels,0,0,2,2,2,2,12};
        PCCanvas *v=[[PCCanvas alloc] initWithFrame:NSMakeRect(0,0,2,2)];
        check([v paint:p] && v.picture.valid,@"initial snapshot");
        first=v.picture;
        pixels[2]=UINT32_MAX; // row padding
        check([v paint:p] && v.picture==first,@"reuse unchanged pixels even with dirty padding");
        memset(pixels,0,sizeof(pixels));
        check([v paint:p] && v.picture!=first,@"publish a new immutable picture");
        replacement=v.picture;
        p.stride=4;
        check(![v paint:p],@"reject a truncated scanline");
        v.picture=nil;
    }
    // Read both versions after releasing the producer and the canvas.
    checkDeferredPicture(first,YES);
    checkDeferredPicture(replacement,NO);
}

typedef struct { uint64_t resident, footprint; } PCMemory;
static PCMemory sampleMemory(void) {
    task_vm_info_data_t vm={0};
    mach_msg_type_number_t count=TASK_VM_INFO_COUNT;
    check(task_info(mach_task_self(),TASK_VM_INFO,(task_info_t)&vm,&count)==KERN_SUCCESS &&
        count>=TASK_VM_INFO_REV1_COUNT && vm.resident_size && vm.phys_footprint,@"AppKit process memory sample");
    return (PCMemory){vm.resident_size,vm.phys_footprint};
}
static double processMS(void) {
    struct rusage usage={0};
    check(getrusage(RUSAGE_SELF,&usage)==0,@"process CPU sample");
    return (usage.ru_utime.tv_sec+usage.ru_stime.tv_sec)*1000.+
        (usage.ru_utime.tv_usec+usage.ru_stime.tv_usec)*.001;
}
static int orderFrameMS(const void *a, const void *b) {
    double x=*(const double *)a, y=*(const double *)b;
    return (x>y)-(x<y);
}
static NSDictionary *sampleOverlay(PCApp *app, NSInteger kind, void (^step)(int)) {
    enum { count=60 };
    [app apply:[PCPick load:@{@"index":@0,@"size":@1,@"place":@(PCClassicFollow)} kind:kind]];
    step(8);
    NSInteger before=app.frames;
    PCMemory initial=sampleMemory(), peak=initial, last=initial;
    double costs[count], cpu=processMS(), start=CACurrentMediaTime();
    for (int i=0;i<count;i++) {
        double began=CACurrentMediaTime();
        step(1);
        costs[i]=(CACurrentMediaTime()-began)*1000;
        if ((i+1)%10==0) {
            last=sampleMemory();
            peak.resident=MAX(peak.resident,last.resident);
            peak.footprint=MAX(peak.footprint,last.footprint);
        }
    }
    double elapsed=(CACurrentMediaTime()-start)*1000;
    cpu=processMS()-cpu;
    qsort(costs,count,sizeof(*costs),orderFrameMS);
    check(app.frames-before==count && app.pet.canvas.picture.valid && app.rear.visible==(kind==PCDuo) &&
        elapsed>0 && cpu>=0 && costs[count-1]>0,@"timed AppKit render path");
    // Synthetic 60 Hz motion time, real elapsed time per synchronous draw.
    // These timings measure work, not the presentation rate of the display.
    return @{@"frames":@(count),@"wall_ms":@(elapsed),@"cpu_ms":@(cpu),
        @"draw_p50_ms":@(costs[count/2-1]),@"draw_p95_ms":@(costs[count*95/100-1]),
        @"resident_start_bytes":@(initial.resident),@"resident_sampled_peak_bytes":@(peak.resident),
        @"resident_end_bytes":@(last.resident),@"footprint_start_bytes":@(initial.footprint),
        @"footprint_sampled_peak_bytes":@(peak.footprint),@"footprint_end_bytes":@(last.footprint)};
}
static void testRuntime(PCApp *app, void (^step)(int)) {
    check(app.timerTicks>=6 && app.timerSpan>0,@"sampled launch timer");
    app.model.muted=YES;
    app.model.reduced=NO;
    app.model.findSpace=NO;
    NSDictionary *solo=sampleOverlay(app,PCCat,step);
    NSDictionary *duo=sampleOverlay(app,PCDuo,step);
    check([app verifyScheduling],@"pause, nested sleep, session switch and resume");
    NSDictionary *report=@{@"launch_timer_ticks":@(app.timerTicks),@"launch_timer_span_ms":@(app.timerSpan*1000),
        @"single":solo,@"duo":duo};
    NSData *json=[NSJSONSerialization dataWithJSONObject:report options:NSJSONWritingSortedKeys error:NULL];
    check(json.length>0,@"native metrics JSON");
    fprintf(stdout,"AppKit runtime %.*s\n",(int)json.length,(const char *)json.bytes);
    NSString *out=NSProcessInfo.processInfo.environment[@"PAW_QA_DIR"];
    if (out.length) check([json writeToFile:[out stringByAppendingPathComponent:@"appkit-runtime.json"]
        atomically:YES],@"save native metrics");
}

// Render only our own view hierarchy, without screen recording or generating
// global input. No access to other windows or the user's desktop is needed.
static BOOL saveSnapshot(NSView *view, NSString *filename) {
    NSString *out=NSProcessInfo.processInfo.environment[@"PAW_QA_DIR"];
    if (!out.length) return YES;
    [view layoutSubtreeIfNeeded];
    [view displayIfNeeded];
    NSBitmapImageRep *bitmap=[view bitmapImageRepForCachingDisplayInRect:view.bounds];
    if (!bitmap) return NO;
    [view cacheDisplayInRect:view.bounds toBitmapImageRep:bitmap];
    // An unrelated right-hand pane once cleared the live preview when
    // AppKit handed it a dirty rect larger than its bounds. Check the actual
    // composited pixels, not just whether a stage image was supplied.
    if (NSWidth(view.bounds)==936 && NSHeight(view.bounds)==578) {
        CGFloat ratio=bitmap.pixelsWide/NSWidth(view.bounds);
        NSColor *(^sample)(int,int)=^NSColor *(int x,int y) {
            return [[bitmap colorAtX:round(x*ratio) y:round(y*ratio)]
                colorUsingColorSpace:NSColorSpace.sRGBColorSpace];
        };
        BOOL colored=NO;
        for (int y=50;y<520;y+=50) {
            NSColor *p=sample(81,y);
            if (fmax(p.redComponent,p.blueComponent)-fmin(p.redComponent,p.blueComponent)>.055) colored=YES;
        }
        check(colored,@"studio preview is hidden");
        check(sample(21,21).alphaComponent>.99 && sample(21,556).alphaComponent>.99 &&
              sample(374,21).alphaComponent>.99 && sample(374,556).alphaComponent>.99,
              @"missing background behind the rounded preview");
    }
    NSData *data=[bitmap representationUsingType:NSBitmapImageFileTypePNG properties:@{}];
    return data.length>1000 && [data writeToFile:[out stringByAppendingPathComponent:filename] atomically:YES];
}

BOOL PCSnapshot(NSView *view, NSString *filename) {
    @autoreleasepool { return saveSnapshot(view,filename); }
}

static NSControl *control(NSView *root, SEL sel, NSInteger tag) {
    for (NSView *child in root.subviews) {
        if ([child isKindOfClass:NSControl.class]) {
            NSControl *item=(NSControl *)child;
            if (item.action==sel && item.tag==tag) return item;
        }
        NSControl *nested=control(child,sel,tag);
        if (nested) return nested;
    }
    return nil;
}
static PCChoice *button(NSView *root, SEL sel, NSInteger tag) {
    NSControl *result=control(root,sel,tag);
    return [result isKindOfClass:PCChoice.class] ? (PCChoice *)result : nil;
}
static void selectMenu(NSView *root,NSString *action,NSInteger tag,NSInteger item) {
    NSPopUpButton *menu=(NSPopUpButton *)control(root,NSSelectorFromString(action),tag);
    check(menu && [menu selectItemWithTag:item],@"popup entry");
    [menu sendAction:menu.action to:menu.target];
}

// Exercise bitmap conversion with a synthetic picture, without TCC access.
static void testSpace(void) {
    uint32_t *pixels=calloc(320*224,sizeof(*pixels));
    CGColorSpaceRef colors=CGColorSpaceCreateDeviceRGB();
    CGContextRef ctx=CGBitmapContextCreate(NULL,640,448,8,640*4,colors,
        kCGBitmapByteOrder32Little | (CGBitmapInfo)kCGImageAlphaPremultipliedFirst);
    CGColorSpaceRelease(colors);
    check(ctx && pixels,@"sample test allocation");
    CGContextSetRGBFillColor(ctx,1,1,1,1);
    CGContextFillRect(ctx,CGRectMake(0,0,640,448));
    CGContextSetRGBFillColor(ctx,0,0,0,1);
    CGContextFillRect(ctx,CGRectMake(0,224,320,224));
    CGImageRef sample=CGBitmapContextCreateImage(ctx);
    check(!PCPaintSpace(NULL,320,224,pixels) && !PCPaintSpace(sample,640,448,pixels),
          @"reject invalid sample buffers");
    check(PCPaintSpace(sample,320,224,pixels) && !(pixels[11*320+21]&0xffffff) &&
          (pixels[11*320+280]&0xffffff)==0xffffff && (pixels[180*320+21]&0xffffff)==0xffffff,
          @"sample orientation and scale");
    CGImageRelease(sample);
    CGContextRelease(ctx);
    free(pixels);
}

#ifdef PAW_PACKS
// Exercise the real controls and reply validation using synthetic JSON
// dictionaries only. No callback is installed during smoke tests.
@interface PCUpdates (OfflineChecks)
- (void)applyCheckReply:(NSDictionary *)reply;
- (void)finishDownload:(NSDictionary *)reply;
- (BOOL)matchesOffer:(NSDictionary *)reply;
- (BOOL)openVerifiedImage:(NSDictionary *)reply;
@end

static void testUpdates(PCApp *app, NSView *root) {
    PCUpdates *updates=app.updates;
    PCModel *model=app.model;
    check(model.testing && !app.update && model.automaticUpdates &&
        model.updateSource==PCSourceAuto,@"offline updater harness");
    BOOL appEntry=NO, packEntry=NO;
    for (NSMenuItem *item in app.item.menu.itemArray) {
        if (item.action==NSSelectorFromString(@"checkApp:")) appEntry=YES;
        if (item.action==NSSelectorFromString(@"checkCompanions:")) packEntry=YES;
    }
    check(appEntry && packEntry && [app.studio.window.title hasSuffix:PCAppVersion()],@"both update commands and installed version");
    check([model sourceForRegion:@"CN"]==PCSourceGitee && [model sourceForRegion:@"cn"]==PCSourceGitee &&
          [model sourceForRegion:@"HK"]==PCSourceGitHub && [model sourceForRegion:@"TW"]==PCSourceGitHub &&
          [model sourceForRegion:@"US"]==PCSourceGitHub && [model sourceForRegion:nil]==PCSourceGitHub,
          @"source follows region independently of language");
    check([model nextCheckDelay:100000]==0,@"first daily check");
    model.lastUpdateCheck=100000;
    check([model nextCheckDelay:100001]==86399 && [model nextCheckDelay:186399]==1 &&
          [model nextCheckDelay:186400]==0,@"one automatic attempt per day");
    [updates schedule];
    [button(root,NSSelectorFromString(@"openUpdates:"),0) performClick:nil];
    NSView *panel=updates.panel.contentView;
    check(updates.panel.visible && panel,@"open updates from Settings");
    [updates checkCompanions:YES];
    check(updates.companions && !updates.busy,@"manual companion scope is available offline");
    [updates checkCompanions:NO];
    PCChoice *checkNow=button(panel,NSSelectorFromString(@"checkNow:"),0);
    check(!updates.companions && checkNow && !checkNow.enabled && !updates.busy &&
        model.lastUpdateCheck==100000 && !updates.available,@"smoke cannot check over the network");
    NSSwitch *automatic=(NSSwitch *)control(panel,NSSelectorFromString(@"automatic:"),0);
    check(automatic!=nil,@"automatic check switch");
    automatic.state=NSControlStateValueOff;
    [automatic sendAction:automatic.action to:automatic.target];
    check(!model.automaticUpdates && [model nextCheckDelay:999999]<0,@"disable automatic checks");

    NSMutableDictionary *offer=[@{@"status":@"available",@"kind":@"app",@"version":@"2.3.2",
        @"ticket":@0,@"name":@"PawCursor-2.3.2-macOS-Universal.dmg",@"source":@"gitee",
        @"bytes":@28000000,@"count":@1,@"newCount":@0} mutableCopy];
    [updates applyCheckReply:offer];
    check(!updates.available,@"reject an offer without a verified ticket");
    offer[@"ticket"]=@7;
    [updates applyCheckReply:offer];
    [updates show];
    PCChoice *download=button(panel,NSSelectorFromString(@"download:"),0);
    check(updates.appAvailable && updates.available && !updates.companions && download && !download.enabled,
          @"app offer without network access");
    check(![updates openVerifiedImage:offer],@"a check reply can never launch an installer");
    check(PCSnapshot(panel,@"07-update-offer.png"),@"app update offer snapshot");
    [button(panel,NSSelectorFromString(@"later:"),0) performClick:nil];
    check(!updates.panel.visible && updates.available,@"later keeps the offer");
    [updates show];

    NSSegmentedControl *scope=(NSSegmentedControl *)control(panel,NSSelectorFromString(@"scope:"),0);
    check(scope!=nil,@"app and companion selector");
    scope.selectedSegment=1;
    [scope sendAction:scope.action to:scope.target];
    check(updates.companions && !updates.available,@"switching scope discards the old ticket");
    offer=[@{@"status":@"available",@"kind":@"companions",@"version":@"",@"ticket":@8,
        @"name":@"Dusk fennec, Moon fox",@"source":@"github",@"count":@2,@"newCount":@3,
        @"bytes":@18000,@"appAvailable":@YES} mutableCopy];
    [updates applyCheckReply:offer];
    check(!updates.available,@"reject inconsistent new companion count");
    offer[@"newCount"]=@1;
    [updates applyCheckReply:offer];
    [updates show];
    download=button(panel,NSSelectorFromString(@"download:"),0);
    check(updates.companions && updates.available && updates.appAvailable && app.studio.updateAvailable &&
        download && !download.enabled,@"companions with no version and a simultaneous app update");
    check(PCSnapshot(panel,@"07-companion-offer.png"),@"companion update offer snapshot");
    offer[@"status"]=@"installed";
    offer[@"ticket"]=@9;
    check(![updates matchesOffer:offer],@"mismatched ticket");
    offer[@"ticket"]=@8;
    check([updates matchesOffer:offer] && ![updates openVerifiedImage:offer],@"companion replies cannot open paths");
    [updates finishDownload:offer];
    [updates show];
    check(!updates.available && updates.appAvailable && !button(panel,NSSelectorFromString(@"download:"),0),
        @"installed companions leave a separate app reminder");
    offer[@"status"]=@"available";
    for (NSString *state in @[@"error",@"cancelled"]) {
        [updates applyCheckReply:offer];
        check(updates.available,@"fresh offer for retry test");
        [updates finishDownload:@{@"status":state}];
        [updates show];
        check(!updates.available && !button(panel,NSSelectorFromString(@"download:"),0),
              @"an interrupted download requires another check and confirmation");
    }

    NSSegmentedControl *sources=(NSSegmentedControl *)control(panel,NSSelectorFromString(@"source:"),0);
    check(sources!=nil,@"source selector");
    sources.selectedSegment=PCSourceGitHub;
    [sources sendAction:sources.action to:sources.target];
    check(!updates.appAvailable && [model sourceForRegion:@"CN"]==PCSourceGitHub,@"manual source clears stale offers");
    PCModel *restored=[[PCModel alloc] initForTest:YES values:model.values];
    check(restored.lastUpdateCheck==100000 && !restored.automaticUpdates &&
          restored.updateSource==PCSourceGitHub,@"update preferences survive relaunch");
    [updates applyCheckReply:@{@"status":@"error"}];
    [updates show];
    check(!updates.available && button(panel,NSSelectorFromString(@"checkNow:"),0)!=nil,@"retry after failure");
    [button(panel,NSSelectorFromString(@"later:"),0) performClick:nil];
    [app.studio.window makeKeyAndOrderFront:nil];
}

// Re-group the bundled portraits in memory so a two-pack fixture can also
// exercise the overflow controls without creating any unsigned companions.
@interface PCPagingModel : PCModel
@property (nonatomic, copy) NSDictionary *largeGallery;
@end
@implementation PCPagingModel
- (NSDictionary *)data { return _largeGallery ?: super.data; }
@end
static void testPaging(void) {
    PCPagingModel *model=[[PCPagingModel alloc] initForTest:YES];
    NSMutableArray *first=[NSMutableArray array], *second=[NSMutableArray array];
    for (int i=0;i<47;i++) [(i<31 ? first : second) addObject:@(i)];
    NSMutableArray *groups=[NSMutableArray array];
    [groups addObject:@{@"key":@"test",@"en":@"Test",@"lines":@[
        @{@"en":@"First",@"ids":first},@{@"en":@"Second",@"ids":second}]}];
    for (int i=47;i<89;i++)
        [groups addObject:@{@"key":[NSString stringWithFormat:@"g%d",i],@"en":@(i).stringValue,
                            @"lines":@[@{@"ids":@[@(i)]}]}];
    NSMutableDictionary *data=[model.data mutableCopy];
    data[@"groups"]=groups;
    model.largeGallery=data;
    PCStudio *ui=[[PCStudio alloc] initWithModel:model];
    ui.window.alphaValue=0;
    [ui show];
    NSView *root=ui.window.contentView;
    SEL group=NSSelectorFromString(@"openGroup:"), pick=NSSelectorFromString(@"pick:");
    SEL species=NSSelectorFromString(@"turnSpecies:"), presets=NSSelectorFromString(@"turnPresets:");
    check(button(root,group,15).art.valid && !button(root,group,16),@"16 species per page");
    [button(root,species,-1) performClick:nil];
    check(button(root,group,42).art.valid && !button(root,group,0),@"wrap to the final species");
    [button(root,species,1) performClick:nil];
    [button(root,group,0) performClick:nil];
    PCChoice *last=button(root,pick,14);
    check(last.art.valid && NSMaxY(last.frame)<471 && !button(root,pick,15),@"15 presets above pager");
    [button(root,presets,1) performClick:nil];
    [button(root,presets,1) performClick:nil];
    check(ui.draft.index==30 && button(root,pick,30).art.valid,@"reach the third preset page");
    selectMenu(root,@"changeLine:",0,31);
    [button(root,presets,-1) performClick:nil];
    check(ui.draft.index==46 && button(root,pick,46).art.valid,@"wrap a second breed independently");
    selectMenu(root,@"changeLine:",0,0);
    check(ui.draft.index==30 && button(root,pick,30).art.valid && !model.live.index,
          @"remember the first breed's page without changing the applied partner");
    [ui close];
}
@interface PCPackCatalog (StockChecks)
+ (NSDictionary *)stockIndex:(NSArray *)views styles:(NSDictionary *)styles files:(NSMutableDictionary *)files;
@end
static void testStockIndex(NSDictionary *styles) {
    NSMutableArray *views=[NSMutableArray array];
    for (int id=0;id<89;id++) [views addObject:[NSString stringWithFormat:@"partner-0-%d.png",id]];
    for (int id=0;id<=40;id++) if (id!=2 && id!=3)
        [views addObject:[NSString stringWithFormat:@"partner-%d-%d.png",id<25 ? 1 : 2,id]];
    NSMutableDictionary *files=[NSMutableDictionary dictionary];
    NSDictionary<NSString *,PCPick *> *all=[PCPackCatalog stockIndex:views styles:styles files:files];
    check(all.count==127 && files.count==128 && all[@"stock.slot-88"].index==88 &&
        all[@"stock.slot-260"].kind==PCBubu && all[@"stock.slot-260"].index==2 &&
        all[@"stock.slot-281"].kind==PCBalls && !all[@"stock.slot-281"].index &&
        all[@"stock.slot-295"].index==14 && !all[@"stock.slot-296"] &&
        [files[@"partner-2-40"] isEqual:@"partner-2-40.png"],@"127 independent stock slots plus the group view");
    for (NSArray *invalid in @[@[@"../partner-0-0.png"],@[@"partner-0-00.png"],@[@"partner-0-89.png"],
        @[@"partner-1-2.png"],@[@"partner-1-3.png"],@[@"partner-1-25.png"],@[@"partner-2-24.png"],
        @[@"partner-2-40.png"],@[@"partner-2-29.png"],@[@"partner-3-0.png"],@[@0],
        @[@"partner-0-0.png",@"partner-0-0.png"]])
        check(![PCPackCatalog stockIndex:invalid styles:styles files:[NSMutableDictionary dictionary]],
            @"reject invalid, repeated or incomplete stock views");
}
static void waitForPacks(PCApp *app, BOOL (^ready)(void), NSString *message) {
    double end=CACurrentMediaTime()+10;
    while (!ready() && CACurrentMediaTime()<end) {
        @autoreleasepool {
            [app pollPackages];
            if (!ready()) [NSThread sleepForTimeInterval:.05];
        }
    }
    check(ready(),message);
}
#endif

@implementation PCApp (Smoke)
#ifdef PAW_PACKS
- (void)smokeStock:(NSString *)fixtures snap:(void (^)(NSString *))snap {
    PCStudio *ui=self.studio;
    PCModel *model=self.model;
    NSView *root=ui.window.contentView;
    NSFileManager *files=NSFileManager.defaultManager;
    NSString *source=[fixtures stringByAppendingPathComponent:@"stock"], *directory=self.companionDirectory;
    NSString *catFile=@"stock.slot-0.paw", *bubuFile=@"stock.slot-256.paw";
    NSString *installedCat=[directory stringByAppendingPathComponent:catFile];
    NSString *installedBubu=[directory stringByAppendingPathComponent:bubuFile];
    check(self.testing && model.testing && directory.isAbsolutePath && !model.catalog.stockCount &&
          ![files fileExistsAtPath:installedCat] && ![files fileExistsAtPath:installedBubu],@"private stock fixtures");
    testStockIndex(model.data[@"styles"]);
    PCPick *cat=[PCPick load:nil kind:PCCat], *bubu=[PCPick load:nil kind:PCBubu], *duo=[PCPick load:nil kind:PCDuo];
    NSImage *catArt=[model thumb:cat], *bubuArt=[model thumb:bubu], *duoArt=[model thumb:duo];
    NSString *catName=[model name:cat], *bubuName=[model name:bubu];
    NSArray *baseCat=[model appearance:cat], *baseBubu=[model appearance:bubu];
    NSDictionary *before=model.values, *extras=model.catalog.ids;
    PCModel *defaults=[[PCModel alloc] initForTest:YES catalog:model.catalog];
    [defaults select:bubu];
    NSMutableDictionary *legacy=[defaults.values mutableCopy];
    [legacy removeObjectForKey:@"lastDefault"];
    NSMutableArray *cap=[baseCat mutableCopy], *scarf=[baseBubu mutableCopy];
    cap[2]=@3; scarf[3]=@2;
    NSDictionary *looks=@{@"0":cap,@"256":scarf};
    PCModel *styled=[[PCModel alloc] initForTest:YES values:@{@"outfits":looks} catalog:model.catalog];

    check([self importPack:[source stringByAppendingPathComponent:catFile]],@"import stock black cat");
    waitForPacks(self,^BOOL{
        return model.catalog.stockCount==1 && ui.window.visible && ui.draft.kind==PCCat && !ui.draft.index;
    },@"preview a stock animal on its original slot");
    SEL pick=NSSelectorFromString(@"pick:");
    check(!ui.draft.packKey && !ui.catalogBusy && [ui.appearance[2] intValue]==2 &&
        [[model name:cat] isEqual:catName] && [model.catalog.ids isEqual:extras] && [model names:PCCat].count==91 &&
        [model.values isEqual:before] && button(root,pick,0).art.valid &&
        ![button(root,pick,0).art.TIFFRepresentation isEqual:catArt.TIFFRepresentation] &&
        [model thumb:bubu]==bubuArt,@"stock preview preserves names, extras, outfits and selection");
    [defaults useCatalog:model.catalog];
    [defaults select:defaults.previous];
    PCModel *migrated=[[PCModel alloc] initForTest:YES values:legacy catalog:model.catalog];
    [migrated select:migrated.previous];
    check([[defaults appearance:cat] isEqual:ui.appearance] && !defaults.outfits.count &&
          [[migrated appearance:cat] isEqual:ui.appearance] && !migrated.outfits.count,
          @"previous default follows updates for both old and new preferences");
    NSArray *matched=ui.appearance;
    PCModel *same=[[PCModel alloc] initForTest:YES values:@{@"outfits":@{@"0":matched}} catalog:model.catalog];
    [same select:bubu];
    same=[[PCModel alloc] initForTest:YES values:same.values catalog:model.catalog];
    [same select:same.previous];
    snap(@"13-stock-cat");

    check([self importPack:[source stringByAppendingPathComponent:bubuFile]],@"import stock Bubu");
    waitForPacks(self,^BOOL{
        return model.catalog.stockCount==2 && ui.draft.kind==PCBubu && !ui.draft.model;
    },@"preview Bubu in place while the gallery is open");
    [styled useCatalog:model.catalog];
    PCModel *copy=[[PCModel alloc] initForTest:YES values:styled.values catalog:model.catalog];
    check([ui.draft.styleKey isEqual:@"256"] && [ui.appearance[2] intValue]==2 && !ui.draft.packKey &&
        [[model name:bubu] isEqual:bubuName] && [model.catalog.ids isEqual:extras] && [model.values isEqual:before] &&
        [styled.outfits isEqual:looks] && [copy.outfits isEqual:looks] && [model thumb:duo]!=duoArt &&
        button(root,pick,0).art.valid && ![button(root,pick,0).art.TIFFRepresentation isEqual:bubuArt.TIFFRepresentation],
        @"revise Bubu and duo thumbnails without replacing custom looks");
    snap(@"14-stock-bubu");
    [button(root,NSSelectorFromString(@"editAppearance:"),0) performClick:nil];
    selectMenu(root,@"wear:",2,3);
    SEL history=NSSelectorFromString(@"history:");
    check(ui.catalogBusy && ![ui previewPack:@"stock.slot-0"],@"protect uncommitted Bubu edits");
    [button(root,history,0) performClick:nil];
    check(!ui.catalogBusy && [ui.appearance[2] intValue]==2,@"undo back to the current Bubu revision");
    check([files removeItemAtPath:installedCat error:NULL],@"remove stock cat revision");
    waitForPacks(self,^BOOL{
        return model.catalog.stockCount==1 && [model thumb:cat]==catArt && [ui.appearance[2] intValue]==2;
    },@"restore the cat independently while Bubu is on stage");
    check([[model appearance:cat] isEqual:baseCat] && ![model.catalog previewForKey:@"stock.slot-0"] &&
        [model.catalog previewForKey:@"stock.slot-256"].kind==PCBubu,@"only current revisions are previewable");
    check([files removeItemAtPath:installedBubu error:NULL],@"remove stock Bubu revision");
    waitForPacks(self,^BOOL{
        return !model.catalog.stockCount && ui.draft.kind==PCBubu && [ui.appearance isEqual:baseBubu];
    },@"restore stock default on stage without dismissing Studio");
    [copy useCatalog:model.catalog];
    [defaults useCatalog:model.catalog];
    [same useCatalog:model.catalog];
    [button(root,history,1) performClick:nil];
    check(ui.catalogBusy && [ui.appearance[2] intValue]==3,@"redo a custom outfit after a stock rollback");
    [button(root,history,0) performClick:nil];
    check(!ui.catalogBusy && [ui.appearance isEqual:baseBubu] && [[same appearance:cat] isEqual:matched],
          @"undo points to the latest default and explicit identical outfits remain custom");
    [button(root,NSSelectorFromString(@"showPresets:"),0) performClick:nil];
    check(button(root,pick,0).art==bubuArt && [model thumb:duo]==duoArt && [model thumb:cat]==catArt &&
        [copy.outfits isEqual:looks] && [[defaults appearance:cat] isEqual:baseCat] &&
        [model.catalog.ids isEqual:extras] && [model.values isEqual:before],@"restore original art and keep every override");
    snap(@"15-stock-restored");
    [self dismiss];
    fprintf(stdout,"AppKit stock OK: 127 slots, group art, preview, defaults, overrides and rollback.\n");
}
- (void)smokePacks:(NSString *)fixtures step:(void (^)(int))step snap:(void (^)(NSString *))snap {
    PCStudio *ui=self.studio;
    NSView *root=ui.window.contentView;
    PCModel *model=self.model;
    NSString *fox=@"paw.fennec-dune", *moon=@"paw.moon-fox";
    NSString *v1=[fixtures stringByAppendingPathComponent:@"packs/paw.fennec-dune.paw"];
    NSString *v2=[fixtures stringByAppendingPathComponent:@"packs-v2/paw.fennec-dune.paw"];
    NSString *other=[fixtures stringByAppendingPathComponent:@"packs/paw.moon-fox.paw"];
    // Smoke uses a private managed library. Only remove the exact files
    // installed below, never the signed fixtures themselves.
    NSFileManager *files=NSFileManager.defaultManager;
    NSString *directory=self.companionDirectory;
    NSString *installedFox=[directory stringByAppendingPathComponent:[fox stringByAppendingString:@".paw"]];
    NSString *installedMoon=[directory stringByAppendingPathComponent:[moon stringByAppendingString:@".paw"]];
    check(self.testing && model.testing && directory.isAbsolutePath &&
        ![files fileExistsAtPath:installedFox] && ![files fileExistsAtPath:installedMoon],
        @"isolated smoke catalog");
    testPaging();
    model.language=0;
    model.reduced=NO;
    model.findSpace=NO;
    NSDictionary *before=model.live.values;
    check([self importPack:v1],@"install signed fennec from menu");
    waitForPacks(self,^BOOL{
        return ui.window.visible && [ui.draft.packKey isEqual:fox];
    },@"open Studio to imported preview");
    check([model.live.values isEqual:before] && !model.outfits.count && !ui.catalogBusy &&
        [model names:PCCat].count==90 && ui.draft.index==89 &&
        [[model name:ui.draft] containsString:@"沙丘"] &&
        [model thumb:ui.draft].valid && [model toyImage:3].valid &&
        button(root,NSSelectorFromString(@"pick:"),89).art.valid,@"non-destructive first preview");
    NSData *portrait=[model thumb:ui.draft].TIFFRepresentation;
    snap(@"10-fennec-dune");
    NSUInteger voices=self.sound.decodedVoices;
    [self playAction:PCTestSound]; step(2);
    NSData *voice=self.sound.voiceData;
    check(self.sound.decodedVoices>voices && voice.length>44,@"fennec voice");
    [button(root,NSSelectorFromString(@"editAppearance:"),0) performClick:nil];
    selectMenu(root,@"wear:",2,2);
    NSArray *custom=[ui.appearance copy];
    check([custom[2] intValue]==2 && ui.catalogBusy && !model.outfits.count &&
          ![ui previewPack:fox] && ![self pollPackages],@"protect uncommitted pack edits");
    [self apply:ui.draft]; step(3);
    check([model.live.packKey isEqual:fox] && [[model appearance:model.live] isEqual:custom] &&
          [model.values[@"slot0"][@"pack"] isEqual:fox] && ![model.values[@"slot0"][@"index"] intValue] &&
          self.pet.canvas.picture.valid,@"apply fennec custom look using stable identity");
    PCModel *copy=[[PCModel alloc] initForTest:YES values:model.values catalog:model.catalog];
    check(copy.live.index==89 && [[copy appearance:copy.live] isEqual:custom],
          @"resolve saved external look on launch");

    [self open];
    check([self importPack:v2],@"import fennec revision");
    waitForPacks(self,^BOOL{
        return [ui.draft.packKey isEqual:fox] && [[model name:ui.draft] containsString:@"暮沙"];
    },@"refresh same-key preview");
    check([model.live.packKey isEqual:fox] && [[model style:ui.draft][@"look"][3] intValue]==1 &&
          [ui.appearance isEqual:custom] && [model thumb:ui.draft].valid &&
          ![portrait isEqual:[model thumb:ui.draft].TIFFRepresentation],@"updated art with prior override");
    snap(@"11-fennec-dusk-custom");
    voices=self.sound.decodedVoices;
    [self playAction:PCTestSound]; step(2);
    check(self.sound.decodedVoices>voices && self.sound.voiceData.length>44 &&
          ![voice isEqual:self.sound.voiceData],@"new revision plays a different voice");
    check([self importPack:other],@"install second companion");
    waitForPacks(self,^BOOL{ return [ui.draft.packKey isEqual:moon]; },@"preview moon fox");
    check(ui.draft.index==90 && [model.live.packKey isEqual:fox],@"preview preserves previous choice");
    [self apply:ui.draft]; step(2);
    check([files removeItemAtPath:installedFox error:NULL],@"remove first test pack");
    waitForPacks(self,^BOOL{
        return !model.catalog.ids[fox] && [model.live.packKey isEqual:moon] && model.live.index==89;
    },@"reindex remaining pack after removal");
    [copy useCatalog:model.catalog];
    check(!model.previous && !model.outfits.count &&
          [model.values[@"outfits"][@"@paw.fennec-dune"] isEqual:custom] &&
          !copy.live.index && [copy.live.packKey isEqual:fox] && [copy thumb:copy.live].valid,
          @"preserve removed identity without applying it to the next occupant");
    PCModel *offline=[[PCModel alloc] initForTest:YES values:model.values catalog:model.catalog];
    check([self importPack:v2],@"reinstall removed companion");
    waitForPacks(self,^BOOL{
        return [ui.draft.packKey isEqual:fox] && ui.window.visible && model.live.index==90;
    },@"reinstall reindexes current partner");
    [copy useCatalog:model.catalog];
    [offline useCatalog:model.catalog];
    check([model.live.packKey isEqual:moon] && [ui.appearance isEqual:custom] &&
          copy.live.index==89 && [[copy appearance:copy.live] isEqual:custom] &&
          [offline.previous.packKey isEqual:fox] && offline.previous.index==89 &&
          [[offline appearance:offline.previous] isEqual:custom],@"restore selection, history and clothes");
    snap(@"12-reinstalled");
    [self dismiss];
    [self smokeStock:fixtures snap:snap];
    check([files removeItemAtPath:installedFox error:NULL] &&
          [files removeItemAtPath:installedMoon error:NULL],@"clean up installed test packs");
    waitForPacks(self,^BOOL{ return [model names:PCCat].count==89; },@"restore built-in catalog");
    step(2);
    check(!model.live.index && [model.live.packKey isEqual:moon] && self.pet.canvas.picture.valid,
          @"render built-in fallback when the active pack disappears");
    fprintf(stdout,"AppKit packs OK: install, preview, apply, voice, revision, reorder, removal and reinstall.\n");
}
#endif
#ifdef PAW_PACKS
// Each user action gets its own event. AppKit can finish activation, focus
// handoff and window ordering before the next action or memory sample.
- (void)probeStudioStep:(NSUInteger)step samples:(NSMutableArray *)samples {
    NSUInteger index=step/4;
    NSString *state=[NSString stringWithFormat:@"step=%lu, editor=%d, album=%d, window=%d, parked=%d",
        (unsigned long)step,self.studio.window.visible,self.home.visible,self.home.window.visible,self.home.parked];
    switch (step%4) {
    case 0: {
        check(self.testing && !self.studio.window.visible && !self.home.window.visible &&
            !self.home.visible && !self.home.parked,[@"closed desktop, " stringByAppendingString:state]);
        PCMemory now=sampleMemory();
        [samples addObject:@{@"closed":@(index),@"resident_bytes":@(now.resident),
                             @"footprint_bytes":@(now.footprint)}];
        if (index==10) {
            NSData *json=[NSJSONSerialization dataWithJSONObject:samples
                options:NSJSONWritingSortedKeys error:NULL];
            check(json.length>0,@"AppKit Studio cycle report");
            NSString *out=NSProcessInfo.processInfo.environment[@"PAW_QA_DIR"];
            if (out.length) check([json writeToFile:[out stringByAppendingPathComponent:@"studio-cycles.json"]
                atomically:YES],@"write AppKit Studio cycle report");
            fprintf(stdout,"AppKit Studio cycles %.*s\n",(int)json.length,(const char *)json.bytes);
            fflush(stdout);
            [self finishTest:0];
            return;
        }
        [self.home open];
        break;
    }
    case 1:
        check(self.home.visible && self.home.window.visible,[@"album open, " stringByAppendingString:state]);
        [self openEditor];
        [self drawAt:CACurrentMediaTime()];
        break;
    case 2:
        check(self.home.parked && self.studio.window.visible && self.studio.stage.picture.valid,
              [@"editor preview, " stringByAppendingString:state]);
        [self dismiss];
        check(!self.studio.window.visible && !self.studio.stage.picture,
            @"editor still visible immediately after dismissal");
        break;
    case 3:
        check(self.home.visible && self.home.window.visible && !self.home.parked &&
            !self.studio.window.visible && !self.studio.stage.picture,
            [@"return to album, " stringByAppendingString:state]);
        [self.home close];
        [self homeClosed];
        [self drawAt:CACurrentMediaTime()];
        check(self.pet.canvas.picture.valid && !self.home.window.visible,@"desktop resumed");
        break;
    }
    dispatch_after(dispatch_time(DISPATCH_TIME_NOW,200*NSEC_PER_MSEC),dispatch_get_main_queue(),^{
        @autoreleasepool {
            @try { [self probeStudioStep:step+1 samples:samples]; }
            @catch (NSException *e) { NSLog(@"Studio cycle test failed: %@",e); [self finishTest:4]; }
        }
    });
}
#endif
- (void)smokeDesktop {
    check(!self.studio.window.visible && self.pet.visible && self.pet.canvas.picture.valid &&
        self.frames>=6,@"desktop launch without opening Studio");
    __block double time=CACurrentMediaTime();
    testRuntime(self,^(int frames) {
        for (int i=0;i<frames;i++) {
            @autoreleasepool { time+=1./60; [self drawAt:time]; }
        }
    });
    fflush(stdout);
#ifdef PAW_PACKS
    [self apply:[PCPick load:@{@"index":@0,@"size":@1,@"place":@(PCClassicFollow)} kind:PCCat]];
    [self drawAt:CACurrentMediaTime()];
    [self probeStudioStep:0 samples:[NSMutableArray array]];
#else
    [self finishTest:0];
#endif
}
- (void)exerciseStudio {
    PCStudio *ui=self.studio;
    NSWindow *window=ui.window;
    PCModel *model=self.model;
    NSView *root=window.contentView;
    check(window.visible && !self.pet.visible,@"studio launch");
    check(self.frames>=6 && ui.stage.picture.valid,@"main run-loop animation timer");
    NSPoint target=[ui.stage convertPoint:NSMakePoint(144,166) toView:root.superview];
    check([root hitTest:target]==ui.stage,@"live preview mouse target");
    check(!ui.stage.mouseDownCanMoveWindow,@"dragging the kitten must not drag Studio");
    check(self.sound.loaded==16,@"decode 16 offline audio clips");
    check([model image:@"AppIcon"].valid && [model image:@"TrayTemplate"].valid &&
          self.item.button.image.template,@"app icon and menu template");
    PCModel *legacy=[[PCModel alloc] initForTest:YES values:@{
        @"active":@0,@"slot0":@{@"index":@13,@"place":@4,@"size":@2,@"screen":@421},
        @"gain0":@67,@"mute":@YES,@"reduced":@YES,@"language":@2}];
    check(legacy.outline && legacy.live.model==13 && legacy.live.display==421 &&
          legacy.live.size==2 && legacy.live.place==4 && legacy.reduced && legacy.muted &&
          legacy.levels[0].integerValue==67 && !legacy.outfits.count,@"2.2 preference migration");
    check(self.item.menu!=nil && self.item.button!=nil,@"status bar");
    [self menuNeedsUpdate:self.item.menu];
    check(self.item.menu.numberOfItems>=11,@"status menu items");
    check(PCButtons(1,NSEventModifierFlagOption)==4 &&
        PCButtons(1,NSEventModifierFlagControl)==2 && PCButtons(2,0)==2,@"trackpad mapping");
    NSPoint local=PCLocal(NSMakePoint(-750,1040),NSMakeRect(-1280,80,1280,1000));
    check(local.x==530 && local.y==40,@"screen origins");
    check([[PCPick load:@{@"index":@88,@"size":@4,@"place":@(PCClassicFollow+1)} kind:PCCat].values[@"place"] intValue]==0,
        @"invalid settings");
    check([PCPick load:@{@"index":@2} kind:PCBubu].model==4,@"reserved expression slots");
    testSpace();
    testHost();
    check(!model.findSpace && !model.reduced && model.distance==0,@"private by default");
    for (int kind=0;kind<4;kind++) for(int i=0;i<8;i++) {
        PCPick *p=[PCPick load:@{@"place":@(i)} kind:kind];
        check(p.place==i && p.spot==(i==PCClassicFollow ? -3 : i==PCPlayful ? -2 : i-1) && p.fixed==(p.spot>=0),
              @"all eight modes for all four partner groups");
    }
    for (int i=0;i<7;i++) check([model toyImage:i].valid,@"toy assets");
    for (int k=0;k<4;k++) {
        PCPick *p=[model.slots[k] copy];
        NSArray *names=[model names:k];
        for (NSInteger i=0;i<(NSInteger)names.count;i++) {
            p.index=i;
            check([model thumb:p].valid,@"gallery art");
        }
    }
    __block double time=CACurrentMediaTime();
    void (^step)(int)=^(int frames){
        for (int i=0;i<frames;i++) {
            @autoreleasepool { time+=1./60; [self drawAt:time]; }
        }
    };
    void (^snap)(NSString *)=^(NSString *name){
        step(2);
        check(ui.stage.picture.valid,@"stage image");
        check(PCSnapshot(root,[name stringByAppendingString:@".png"]),name);
    };
    window.appearance=[NSAppearance appearanceNamed:NSAppearanceNameAqua];
    step(15);
    check(PCSnapshot(ui.stage,@"00-stage.png"),@"standalone live stage");
    snap(@"01-species");
    check([model names:PCCat].count==89,@"pets gallery count");
    NSMutableIndexSet *reachable=[NSMutableIndexSet indexSet];
    NSInteger groupIndex=0;
    for (NSDictionary *group in model.data[@"groups"]) {
        NSButton *tile=button(root,NSSelectorFromString(@"openGroup:"),groupIndex++);
        check(tile && [(PCChoice *)tile art].valid,@"species tile");
        [tile performClick:nil];
        for (NSDictionary *line in group[@"lines"]) {
            if ([group[@"lines"] count]>1)
                selectMenu(root,@"changeLine:",0,[line[@"ids"][0] integerValue]);
            for (NSNumber *n in line[@"ids"]) {
                NSInteger idx=n.integerValue;
                check(idx>=0 && idx<89 && ![reachable containsIndex:idx],@"unique animal preset");
                [reachable addIndex:idx];
                PCChoice *choice=button(root,NSSelectorFromString(@"pick:"),idx);
                check(choice.art.valid && [model.words[@"petMoves"][idx] count]==13,@"reachable preset and actions");
            }
        }
        [button(root,NSSelectorFromString(@"showSpecies:"),0) performClick:nil];
    }
    check(reachable.count==89,@"all grouped presets reachable");
    [ui look:0]; snap(@"01-cats");
    // No synthetic sendAction: the last colour can be pending in AppKit
    // while the next frame or the Apply button consumes the draft.
    [ui look:6];
    [button(root,NSSelectorFromString(@"editAppearance:"),0) performClick:nil];
    for (NSNumber *print in @[@0,@17]) {
        if (print.intValue) selectMenu(root,@"wear:",0,print.integerValue);
        selectMenu(root,@"wear:",3,1);
        NSColorWell *body=(NSColorWell *)control(root,NSSelectorFromString(@"paint:"),0);
        NSColorWell *neck=(NSColorWell *)control(root,NSSelectorFromString(@"paint:"),7);
        check(body && neck && body.continuous && neck.continuous,@"live Siamese colour wells");
        body.color=[NSColor colorWithSRGBRed:.6 green:.4 blue:.2 alpha:1];
        step(1);
        check([ui.appearance[4] unsignedIntValue]==0xff996633u &&
              [ui.appearance[3] intValue]==1,@"Siamese stage received colour and scarf on the next frame");
        neck.color=[NSColor colorWithSRGBRed:.2 green:.4 blue:.6 alpha:1];
        PCModel *probe=[[PCModel alloc] initForTest:YES];
        [probe select:ui.draft outfits:ui.draftOutfits];
        PCModel *again=[[PCModel alloc] initForTest:YES values:probe.values];
        NSArray *persisted=[again appearance:again.live];
        check(again.live.model==6 && [persisted[0] isEqual:print] &&
              [persisted[4] unsignedIntValue]==0xff996633u && [persisted[11] unsignedIntValue]==0xff336699u &&
              [persisted[3] intValue]==1 && !model.outfits.count,@"Apply samples neck colour even before the next frame");
        snap(print.intValue ? @"01-lynx-point" : @"01-siamese");
        [button(root,NSSelectorFromString(@"resetLook:"),0) performClick:nil];
        check(!ui.draftOutfits.count,@"reset Siamese including delayed colour");
    }
    // Switch tabs in the same turn as the final sample, then go back to
    // presets. Neither operation should lose or apply the draft.
    NSColorWell *lateWell=(NSColorWell *)control(root,NSSelectorFromString(@"paint:"),0);
    lateWell.color=[NSColor colorWithSRGBRed:.2 green:.2 blue:.4 alpha:1];
    [ui page:1];
    check([ui.appearance[4] unsignedIntValue]==0xff333366u && !lateWell.target && !model.outfits.count,
          @"leave editor with a pending colour");
    [ui page:0];
    [button(root,NSSelectorFromString(@"editAppearance:"),0) performClick:nil];
    NSColorWell *otherWell=(NSColorWell *)control(root,NSSelectorFromString(@"paint:"),0);
    otherWell.color=[NSColor colorWithSRGBRed:.4 green:.2 blue:.2 alpha:1];
    [button(root,NSSelectorFromString(@"showPresets:"),0) performClick:nil];
    check([ui.appearance[4] unsignedIntValue]==0xff663333u,@"back to presets keeps the final colour");
    [ui look:0];
    check([ui.appearance[4] unsignedIntValue]!=0xff663333u,@"colour belongs to the original coat");
    [ui look:6];
    [button(root,NSSelectorFromString(@"editAppearance:"),0) performClick:nil];
    [button(root,NSSelectorFromString(@"history:"),0) performClick:nil];
    check([ui.appearance[4] unsignedIntValue]==0xff333366u,@"undo after returning to the editor");
    [button(root,NSSelectorFromString(@"resetLook:"),0) performClick:nil];
    check(!ui.draftOutfits.count && !model.outfits.count,@"draft reset does not write to the desktop");
    [ui page:0]; [ui look:0];
    for (NSInteger idx=12;idx<=13;idx++) {
        [ui look:idx==12 ? 14 : 0];
        PCChoice *pet=button(root,NSSelectorFromString(@"pick:"),idx);
        check(pet!=nil && pet.art.valid,@"new pet thumbnail");
        [pet performClick:nil]; step(30);
        check(ui.draft.index==idx && model.live.index==0,@"new pet preview");
        check([PCPick load:ui.draft.values kind:PCCat].index==idx,@"new pet settings");
        snap(idx==12 ? @"01-red-panda" : @"01-cameo");
    }
    [ui look:34];
    [button(root,NSSelectorFromString(@"editAppearance:"),0) performClick:nil];
    selectMenu(root,@"wear:",0,13);
    selectMenu(root,@"wear:",2,2);
    selectMenu(root,@"wear:",3,1);
    NSSegmentedControl *hair=(NSSegmentedControl *)control(root,NSSelectorFromString(@"hair:"),0);
    check(hair!=nil,@"hamster coat length");
    hair.selectedSegment=1;
    [hair sendAction:hair.action to:hair.target];
    NSColorWell *coatWell=(NSColorWell *)control(root,NSSelectorFromString(@"paint:"),0);
    check(coatWell!=nil,@"coat color well");
    coatWell.color=[NSColor colorWithSRGBRed:.2 green:.4 blue:.6 alpha:1];
    [coatWell sendAction:coatWell.action to:coatWell.target];
    NSArray *custom=[ui.appearance copy];
    check([custom[0] intValue]==13 && [custom[1] intValue]==1 && [custom[2] intValue]==2 &&
          [custom[3] intValue]==1 && [custom[4] unsignedIntValue]==0xff336699u,@"ARGB, markings, hair and accessories");
    snap(@"01-hamster-look");
    [button(root,NSSelectorFromString(@"resetLook:"),0) performClick:nil];
    check([ui.appearance isEqual:[model style:ui.draft][@"look"]],@"reset preset");
    [button(root,NSSelectorFromString(@"history:"),0) performClick:nil];
    check([ui.appearance isEqual:custom] && !model.outfits.count,@"undo stays a draft");
    [button(root,NSSelectorFromString(@"history:"),1) performClick:nil];
    check(!ui.draftOutfits.count,@"redo reset");
    [button(root,NSSelectorFromString(@"history:"),0) performClick:nil];
    PCModel *saved=[[PCModel alloc] initForTest:YES];
    [saved select:ui.draft outfits:ui.draftOutfits];
    PCModel *copy=[[PCModel alloc] initForTest:YES values:saved.values];
    check(copy.live.model==34 && [[copy appearance:copy.live] isEqual:custom],@"custom outfit survives relaunch");
    [ui look:82]; step(4);
    [button(root,NSSelectorFromString(@"showPresets:"),0) performClick:nil];
    snap(@"01-parrots");
    [ui page:1];
    check([button(root,NSSelectorFromString(@"play:"),4).title isEqual:model.words[@"petMoves"][82][3]],
        @"per-species action names");
    NSUInteger before=self.sound.decodedVoices;
    [button(root,NSSelectorFromString(@"play:"),PCTestSound) performClick:nil];
    step(2);
    check(self.sound.decodedVoices>before,@"species PCM preview decoded");
    before=self.sound.decodedVoices;
    model.muted=YES;
    [self playAction:PCTestSound]; step(2);
    check(self.sound.decodedVoices==before,@"mute suppresses preview");
    model.muted=NO;
    [ui page:0];
    [ui look:34];
    check([ui.appearance isEqual:custom],@"switching presets preserves drafts");
    [ui look:0]; step(2);
    NSEvent *optionClick=[NSEvent mouseEventWithType:NSEventTypeLeftMouseDown
        location:[ui.stage convertPoint:NSMakePoint(171,195) toView:nil]
        modifierFlags:NSEventModifierFlagOption timestamp:time windowNumber:window.windowNumber
        context:nil eventNumber:1 clickCount:1 pressure:1];
    [ui.stage mouseDown:optionClick]; step(15);
    PCChoice *coat=button(root,NSSelectorFromString(@"pick:"),3);
    check(coat!=nil,@"cat click target");
    [coat performClick:nil];
    check(ui.draft.index==3 && model.live.index==0,@"preview is not live");
    [ui page:1];
    PCChoice *meow=button(root,NSSelectorFromString(@"play:"),4);
    check(meow!=nil,@"action click target");
    [meow performClick:nil]; step(17);
    snap(@"02-actions");
    [ui page:0]; [ui family:PCBubu]; step(12);
    snap(@"03-bubu");
    [ui pin];
    check(ui.draft.place==5 && ui.draft.pinX>=0 && ui.draft.pinY<=1,@"free placement");
    [ui family:PCBalls]; [self playAction:5]; step(18);
    snap(@"04-balls");
    [ui family:PCDuo]; [self playAction:9]; step(22);
    check(PCSnapshot(ui.stage,@"00-duo.png"),@"standalone duo stage");
    snap(@"05-duo");
    [ui family:PCCat]; [ui page:2]; step(3);
    snap(@"06-toys");
    NSURL *user=[NSBundle.mainBundle URLForResource:@"toy-3" withExtension:@"png"];
    check([model importPNG:user] && model.custom.valid && model.toy==6,@"custom PNG");
    model.language=2; model.hotkeyAvailable=YES;
    window.appearance=[NSAppearance appearanceNamed:NSAppearanceNameDarkAqua];
    [ui page:3]; [ui refresh];
    NSSwitch *outline=(NSSwitch *)control(root,NSSelectorFromString(@"toggle:"),9);
    check(outline && model.outline,@"outline switch enabled by default");
    outline.state=NSControlStateValueOff;
    [outline sendAction:outline.action to:outline.target];
    check(!model.outline,@"outline change");
    snap(@"07-settings-en-dark");
    NSInteger savedMode=ui.draft.place;
    ui.draft.place=PCClassicFollow;
    [ui page:3];
    NSSwitch *guard=(NSSwitch *)control(root,NSSelectorFromString(@"toggle:"),10);
    NSSwitch *mark=(NSSwitch *)control(root,NSSelectorFromString(@"toggle:"),11);
    NSSwitch *clearance=(NSSwitch *)control(root,NSSelectorFromString(@"toggle:"),12);
    check(PCClassifyPointer(nil)==PCShapeUnavailable && PCClassifyPointer(NSCursor.arrowCursor)==0 &&
          PCClassifyPointer(NSCursor.pointingHandCursor)==0 && PCClassifyPointer(NSCursor.IBeamCursor)==PCTextCursor &&
          PCClassifyPointer(NSCursor.IBeamCursorForVerticalLayout)==PCTextCursor &&
          PCClassifyPointer(NSCursor.crosshairCursor)==PCPrecision &&
          PCClassifyPointer(NSCursor.resizeUpDownCursor)==PCPrecision,@"system pointer categories");
    check(model.pointerPolicy==4 && clearance && clearance.state==NSControlStateValueOn &&
          guard && mark && guard.state==NSControlStateValueOn && mark.state==NSControlStateValueOn,
          @"classic protection enabled by default");
    snap(@"07-classic-en-dark");
    guard.state=NSControlStateValueOff;
    [guard sendAction:guard.action to:guard.target];
    check(model.pointerPolicy==5,@"classic drag choice");
    clearance=(NSSwitch *)control(root,NSSelectorFromString(@"toggle:"),12);
    clearance.state=NSControlStateValueOff;
    [clearance sendAction:clearance.action to:clearance.target];
    check(!model.keepClear && model.pointerPolicy==5,@"classic head clearance");
    model.pointerPolicy=4;
    model.keepClear=YES;
    ui.draft.place=savedMode;
    [ui page:3];
#ifdef PAW_PACKS
    testUpdates(self,root);
#endif
    [ui page:0]; [ui family:PCBubu]; [ui look:14]; step(18);
    snap(@"07-bubu-en-dark");
    for (int lang=1;lang<5;lang++) {
        model.language=lang;
        [ui refresh];
        [ui family:lang%4];
        [ui page:0]; step(2);
        snap([NSString stringWithFormat:@"08-gallery-%d",lang]);
    }
    [self dismiss]; step(4);
    check(!window.visible && model.live.kind==0 && model.live.index==0 &&
          !model.outfits.count,@"dismiss cancels draft");
    check(self.pet.visible && !self.pet.opaque && self.pet.ignoresMouseEvents &&
        !self.pet.canBecomeKeyWindow && !self.pet.hasShadow,@"transparent desktop panel");
    check(self.pet.canvas.picture.valid && self.accessory.visible && self.accessory.ignoresMouseEvents,
        @"click-through toy and pet");
    check(PCSnapshot(self.pet.canvas,@"09-transparent.png"),@"transparent picture");
    [self togglePause]; step(1);
    check(model.paused && !self.pet.visible && !self.accessory.visible,@"pause");
    [self togglePause]; step(2);
    check(!model.paused && self.pet.visible,@"resume");
    [self open]; [ui family:PCBubu]; [ui look:2]; [ui pin];
    PCChoice *apply=button(root,NSSelectorFromString(@"apply:"),0);
    check(apply!=nil,@"apply click target");
    [apply performClick:nil]; step(3);
    check(model.live.kind==PCBubu && model.live.model==4 && model.live.place==5 &&
        model.previous.kind==PCCat && !window.visible && !self.accessory.visible,@"apply, pin and history");
    for (NSInteger k=2;k<=3;k++) {
        [self apply:model.slots[k]]; step(2);
        [self react:4 scroll:0]; step(6);
        check(self.pet.visible && self.pet.canvas.picture.valid,@"desktop gallery");
        check(self.rear.visible==(k==PCDuo) && self.rear.ignoresMouseEvents,@"duo layering");
        if (k==PCDuo) check(self.rear.canvas.picture.valid && self.rear.level<self.pet.level,@"cat behind Bubu");
    }
    [self apply:model.previous]; step(1);
    check(model.live.kind==PCBalls && model.previous.kind==PCDuo && !self.rear.visible,@"restore previous");
    model.levels[PCBalls]=@61;
    model.muted=YES; step(1);
    check([model gain:PCBalls]==0,@"mute");
    model.muted=NO;
    check([model gain:PCBalls]==61 && [model gain:PCCat]==35,@"independent gain");
    model.distance=2;model.findSpace=YES;model.reduced=YES;
    model.slots[PCCat].place=PCClassicFollow;model.pointerPolicy=12;model.keepClear=NO;model.slots[PCDuo].place=PCCustom;
    PCModel *restored=[[PCModel alloc] initForTest:YES values:model.values];
    check(!restored.outline && restored.findSpace && restored.reduced && restored.distance==2 &&
          restored.slots[PCCat].spot==-3 && restored.pointerPolicy==12 && !restored.keepClear && restored.slots[PCDuo].spot==4,@"companion preferences");
    check([restored.values isEqual:model.values] && restored.custom.valid &&
        restored.slots[PCBubu].place==5 && restored.previous.kind==PCDuo,@"preference round trip");
#ifdef PAW_PACKS
    NSString *fixtures=NSProcessInfo.processInfo.environment[@"PAWCURSOR_PACK_TEST_DIR"];
    if (fixtures.length) [self smokePacks:[NSURL fileURLWithPath:fixtures].path step:step snap:snap];
    check([self.home verify],@"album window, input, settings and disposal");
#endif
}
- (void)smoke {
    @autoreleasepool { [self exerciseStudio]; }
    __block double time=CACurrentMediaTime();
    testRuntime(self,^(int frames) {
        for (int i=0;i<frames;i++) {
            @autoreleasepool { time+=1./60; [self drawAt:time]; }
        }
    });
    fprintf(stdout,"AppKit OK: %ld frames, %lu WAVs decoded, %lu play calls accepted, 5 languages, 4 roles, apply/back, pause and mouse passthrough.\n",
        (long)self.frames,(unsigned long)self.sound.loaded,(unsigned long)self.sound.triggered);
    fflush(stdout);
    [self finishTest:0];
}
@end
