#ifdef PAW_PACKS
#import "App.h"
#import "Controls.h"

// The shared managed updater fetches metadata, verifies the signed manifest,
// retries through the other mirror and verifies each chosen file. The
// desktop renderer never waits for that work or owns any part of its buffers.
enum { PCCheck=1, PCDownload=2, PCCancelUpdate=3, PCProgress=4,
       PCCompanionCheck=5, PCAppCheck=6, PCMacDMG=1 };
typedef NS_ENUM(NSInteger, PCUpdateState) {
    PCWaiting, PCChecking, PCUpToDate, PCReady, PCDownloading, PCOpening, PCInstalled,
    PCCheckFailed, PCDownloadFailed, PCOpenFailed, PCCancelling, PCCancelled
};

#define T(zh,en) (_model.language<=1 ? @zh : @en)
#define F(x,y,w,h) NSMakeRect((x),(y),(w),(h))

static NSDictionary *invoke(PawUpdate bridge, int operation, int source, int ticket) {
    uint8_t bytes[8192];
    int count=bridge(operation,source,PCMacDMG,ticket,bytes,(int)sizeof(bytes));
    if (count<=0 || (size_t)count>sizeof(bytes)) return nil;
    if (!bytes[count-1]) count--;
    NSData *payload=[NSData dataWithBytes:bytes length:(NSUInteger)count];
    id result=[NSJSONSerialization JSONObjectWithData:payload options:0 error:nil];
    return [result isKindOfClass:NSDictionary.class] ? result : nil;
}

static NSString *server(NSInteger source) {
    return source==PCSourceGitee ? @"Gitee" : @"GitHub";
}

static void note(NSView *page, NSRect rect, NSString *text) {
    NSTextField *field=PCLabel(page,rect,text,12,NSFontWeightRegular);
    field.textColor=NSColor.secondaryLabelColor;
    field.lineBreakMode=NSLineBreakByWordWrapping;
    field.maximumNumberOfLines=3;
    field.cell.wraps=YES;
    field.cell.scrollable=NO;
}

@implementation PCUpdates {
    PCModel *_model;
    PawUpdate _bridge;
    PCUpdateState _state;
    NSTimer *_schedule, *_poll;
    NSProgressIndicator *_progress;
    PCChoice *_approval;
    int _operation, _source, _ticket, _count, _newCount;
    BOOL _automatic, _offered, _cancelled, _stopped, _appHint, _suspended;
    NSString *_version, *_fileName;
    long long _bytes;
    NSTimeInterval _lastAttempt;
}
- (instancetype)initWithModel:(PCModel *)model bridge:(PawUpdate)bridge {
    if ((self=[super init])) {
        _model=model;
        NSDictionary *env=NSProcessInfo.processInfo.environment;
        if (!model.testing && !env[@"CI"] && !env[@"GITHUB_ACTIONS"] && !env[@"PAW_QA_DIR"] &&
            !env[@"PAW_DISABLE_UPDATES"] && !env[@"PAWCURSOR_PACK_TEST_DIR"] &&
            !env[@"XCTestConfigurationFilePath"] &&
            ![NSProcessInfo.processInfo.arguments containsObject:@"--smoke-test"])
            _bridge=bridge;
    }
    return self;
}
- (NSInteger)preferred {
    NSString *region=[NSLocale.currentLocale objectForKey:NSLocaleCountryCode];
    return [_model sourceForRegion:region];
}
- (BOOL)available { return _ticket>0; }
- (BOOL)appAvailable { return _appHint || (self.available && !_companions); }
- (BOOL)busy { return _operation!=0 || _panel.attachedSheet!=nil; }
- (void)setTicket:(int)ticket {
    _ticket=ticket;
    if (_availabilityChanged) _availabilityChanged(self.available || self.appAvailable);
}
- (void)schedule {
    [_schedule invalidate]; _schedule=nil;
    if (!_bridge || _stopped || _suspended || _operation || !_model.automaticUpdates) return;
    NSTimeInterval remaining=[_model nextCheckDelay:NSDate.date.timeIntervalSince1970];
    __weak PCUpdates *weak=self;
    // Avoid competing with startup work. A one-shot timer also covers a
    // resident app that stays open across several days.
    _schedule=[NSTimer scheduledTimerWithTimeInterval:fmax(30,remaining) repeats:NO block:^(NSTimer *timer){
        PCUpdates *s=weak;
        if (!s || !s->_model.automaticUpdates) return;
        // Do not replace the ticket while somebody is reading or approving it.
        if (s.busy || (s.panel.visible && s.available) ||
            [s->_model nextCheckDelay:NSDate.date.timeIntervalSince1970]>0) [s schedule];
        else [s start:PCCheck automatic:YES];
    }];
    _schedule.tolerance=5;
}
- (void)stop {
    _stopped=YES;
    [_schedule invalidate]; _schedule=nil;
    [self stopProgress];
    if (_operation && _bridge) _bridge(PCCancelUpdate,_source,PCMacDMG,_ticket,NULL,0);
    [_panel orderOut:nil];
}
- (void)stopProgress {
    [_poll invalidate]; _poll=nil;
    [_progress stopAnimation:nil];
}
- (void)watchProgress {
    [self stopProgress];
    if (_operation!=PCDownload || _cancelled || _stopped || _suspended || !_panel.visible ||
        !(_panel.occlusionState&NSWindowOcclusionStateVisible)) return;
    if (_progress.indeterminate) [_progress startAnimation:nil];
    [self pollProgress];
    __weak PCUpdates *weak=self;
    _poll=[NSTimer scheduledTimerWithTimeInterval:.25 repeats:YES block:^(NSTimer *timer){
        [weak pollProgress];
    }];
    _poll.tolerance=.03;
}
- (void)setSuspended:(BOOL)suspended {
    if (suspended==_suspended) return;
    _suspended=suspended;
    [self schedule];
    [self watchProgress];
}
- (void)windowWillClose:(NSNotification *)note { [self stopProgress]; }
- (void)windowDidChangeOcclusionState:(NSNotification *)note { [self watchProgress]; }
- (void)pollProgress {
    if (!_bridge || _operation!=PCDownload || !_progress || !_panel.visible || _cancelled) return;
    int percent=_bridge(PCProgress,_source,PCMacDMG,_ticket,NULL,0);
    if (percent<0) {
        if (!_progress.indeterminate) { _progress.indeterminate=YES; [_progress startAnimation:nil]; }
    } else {
        if (_progress.indeterminate) { [_progress stopAnimation:nil]; _progress.indeterminate=NO; }
        _progress.doubleValue=MIN(percent,100);
    }
}
- (void)start:(int)operation automatic:(BOOL)automatic {
    if (!_bridge || _operation || _stopped || _suspended) return;
    if (automatic && (!_model.automaticUpdates || operation!=PCCheck ||
        [_model nextCheckDelay:NSDate.date.timeIntervalSince1970]>0)) return;
    if (operation==PCDownload && (!self.available || automatic)) return;
    if (operation!=PCCheck && operation!=PCCompanionCheck && operation!=PCAppCheck && operation!=PCDownload)
        return;
    [_schedule invalidate]; _schedule=nil;
    _cancelled=NO;
    _operation=operation; _automatic=automatic;
    if (operation!=PCDownload) {
        _lastAttempt=NSDate.date.timeIntervalSince1970;
        // Only the combined daily attempt covers both installed components.
        // A manual companion check must not postpone the next app check.
        if (operation==PCCheck) {
            _model.lastUpdateCheck=_lastAttempt;
            [_model save];
        }
        if (operation!=PCCompanionCheck) _appHint=NO;
        [self setTicket:0];
        _source=(int)self.preferred;
        _state=PCChecking;
    } else {
        _state=PCDownloading;
    }
    [self render];
    PawUpdate run=_bridge;
    int ticket=_ticket, source=_source;
    dispatch_async(dispatch_get_global_queue(QOS_CLASS_UTILITY,0),^{
        @autoreleasepool {
            NSDictionary *reply=invoke(run,operation,source,ticket);
            dispatch_async(dispatch_get_main_queue(),^{
                if (!self->_stopped) [self complete:reply];
            });
        }
    });
}
- (BOOL)matchesOffer:(NSDictionary *)reply {
    return _ticket>0 && [@(_ticket) isEqual:reply[@"ticket"]] &&
        [(_companions ? @"companions" : @"app") isEqual:reply[@"kind"]] &&
        [_fileName isEqual:reply[@"name"]] && [@(_bytes) isEqual:reply[@"bytes"]] &&
        (_companions ? [@(_count) isEqual:reply[@"count"]] : [_version isEqual:reply[@"version"]]);
}
- (BOOL)openVerifiedImage:(NSDictionary *)reply {
    if (!_bridge || _companions || _operation!=PCDownload || _automatic || _cancelled ||
        ![reply[@"status"] isEqual:@"downloaded"] || ![self matchesOffer:reply]) return NO;
    NSString *path=reply[@"path"];
    if (![path isKindOfClass:NSString.class] || !path.isAbsolutePath ||
        ![path.lastPathComponent isEqual:_fileName] ||
        ![path.pathExtension.lowercaseString isEqual:@"dmg"] ||
        ![path.stringByStandardizingPath isEqual:path]) return NO;
    // The bridge creates a unique directory for this ticket in the update cache.
    NSString *root=[NSHomeDirectory() stringByAppendingPathComponent:@"Library/Caches/PawCursor/Updates"];
    NSString *folder=path.stringByDeletingLastPathComponent;
    if (![folder.stringByDeletingLastPathComponent isEqual:root] ||
        ![folder.stringByResolvingSymlinksInPath isEqual:
            [root.stringByResolvingSymlinksInPath stringByAppendingPathComponent:folder.lastPathComponent]]) return NO;
    NSDictionary *file=[NSFileManager.defaultManager attributesOfItemAtPath:path error:nil];
    if (![file[NSFileType] isEqual:NSFileTypeRegular] || _bytes<=0 ||
        [file[NSFileSize] longLongValue]!=_bytes) return NO;
    // Let LaunchServices open the verified local image. Installation is manual.
    return [NSWorkspace.sharedWorkspace openURL:[NSURL fileURLWithPath:path]];
}
- (void)applyCheckReply:(NSDictionary *)reply {
    NSString *status=reply[@"status"], *kind=reply[@"kind"];
    NSString *version=reply[@"version"], *name=reply[@"name"];
    BOOL companions=[kind isEqual:@"companions"];
    _state=PCCheckFailed;
    [self setTicket:0];
    if ([reply[@"source"] isEqual:@"github"]) _source=PCSourceGitHub;
    else if ([reply[@"source"] isEqual:@"gitee"]) _source=PCSourceGitee;
    else return;
    if ((_operation==PCCompanionCheck && !companions) || (_operation==PCAppCheck && companions)) return;
    if ([status isEqual:@"current"]) {
        _state=PCUpToDate;
        if (_operation==PCCheck) _companions=NO;
        return;
    }
    long long size=[reply[@"bytes"] isKindOfClass:NSNumber.class] ? [reply[@"bytes"] longLongValue] : 0;
    int ticket=[reply[@"ticket"] isKindOfClass:NSNumber.class] ? [reply[@"ticket"] intValue] : 0;
    if (![status isEqual:@"available"] || ticket<=0 || size<=0 ||
        ![name isKindOfClass:NSString.class] || !name.length) return;
    if (companions) {
        if (![reply[@"count"] isKindOfClass:NSNumber.class] || ![reply[@"newCount"] isKindOfClass:NSNumber.class])
            return;
        int count=[reply[@"count"] intValue], added=[reply[@"newCount"] intValue];
        if (count<=0 || added<0 || added>count || (_operation==PCCheck && added)) return;
        _count=count; _newCount=added;
        if ([reply[@"appAvailable"] isEqual:@YES]) _appHint=YES;
        _version=nil;
    } else {
        if (![kind isEqual:@"app"] || ![version isKindOfClass:NSString.class] ||
            !version.length || version.length>=48 || ![name.lastPathComponent isEqual:name] ||
            ![name.pathExtension.lowercaseString isEqual:@"dmg"]) return;
        _version=[version copy];
        _appHint=NO;
    }
    _companions=companions;
    _fileName=[name copy]; _bytes=size;
    _state=PCReady;
    _offered=!_automatic || _panel.visible;
    [self setTicket:ticket];
}
- (void)finishDownload:(NSDictionary *)reply {
    NSString *status=reply[@"status"];
    // A cancellation can cross an already committed pack replacement.
    // Report what actually happened. A pack reply can never open a path.
    if (_companions && [status isEqual:@"installed"]) {
        _state=[self matchesOffer:reply] ? PCInstalled : PCDownloadFailed;
    } else if (_cancelled || [status isEqual:@"cancelled"]) {
        _state=PCCancelled;
    } else {
        _state=PCDownloadFailed;
        if (!_companions && [status isEqual:@"downloaded"]) {
            _state=[self openVerifiedImage:reply] ? PCOpening : PCOpenFailed;
        }
    }
    // Confirmation consumes the ticket even if the transfer is cancelled.
    // A retry always goes through a fresh check and a new confirmation.
    [self setTicket:0];
}
- (void)complete:(NSDictionary *)reply {
    [self stopProgress];
    if (_operation==PCDownload) [self finishDownload:reply];
    else if (_cancelled || [reply[@"status"] isEqual:@"cancelled"]) _state=PCCancelled;
    else [self applyCheckReply:reply];
    _operation=0;
    [self render];
    [self schedule];
}
- (void)configureAutomatic:(BOOL)enabled source:(NSInteger)source {
    if (!self.busy && source>=0 && source<=2 && _model.updateSource!=source) {
        _model.updateSource=source;
        _appHint=NO;
        [self setTicket:0]; _state=PCWaiting;
    }
    _model.automaticUpdates=enabled;
    [_model save];
    if (!enabled && _operation==PCCheck && _automatic) [self cancel:nil];
    [self schedule]; [self render];
}
- (void)automatic:(NSSwitch *)sender {
    _model.automaticUpdates=sender.state==NSControlStateValueOn;
    [_model save];
    if (!_model.automaticUpdates && _operation==PCCheck && _automatic) [self cancel:nil];
    [self schedule]; [self render];
}
- (void)source:(NSSegmentedControl *)sender {
    if (self.busy || sender.selectedSegment<0 || sender.selectedSegment>2 ||
        _model.updateSource==sender.selectedSegment) return;
    _model.updateSource=sender.selectedSegment;
    [_model save];
    _appHint=NO;
    [self setTicket:0]; _state=PCWaiting;
    [self render];
}
- (void)selectCompanions:(BOOL)companions {
    if (self.busy || _companions==companions) return;
    if (!_companions && self.available) _appHint=YES;
    _companions=companions;
    _lastAttempt=0;
    [self setTicket:0]; _state=PCWaiting;
    [self render];
}
- (void)scope:(NSSegmentedControl *)sender {
    [self selectCompanions:sender.selectedSegment==1];
}
- (void)checkNow:(id)sender {
    if (!self.busy) [self start:_companions ? PCCompanionCheck : PCAppCheck automatic:NO];
}
- (void)checkCompanions:(BOOL)companions {
    if (self.busy) { [self show]; return; }
    [self selectCompanions:companions];
    [self show];
    if (!self.available) [self checkNow:nil];
}
- (NSString *)actionTitle {
    return _companions ? T("下载并安装","Download & install") : T("下载并打开","Download & open");
}
- (NSString *)downloadSize {
    if (_bytes<1000) return [NSString stringWithFormat:@"%lld B",_bytes];
    if (_bytes<1000000) return [NSString stringWithFormat:@"%.1f KB",_bytes/1000.];
    return [NSString stringWithFormat:@"%.1f MB",_bytes/1000000.];
}
- (NSString *)companionSummary {
    return _newCount ? [NSString stringWithFormat:T("共 %d 个伙伴，含 %d 个新伙伴","%d companions, including %d new"),_count,_newCount] :
        [NSString stringWithFormat:T("%d 个伙伴可更新","Companion updates (%d)"),_count];
}
- (void)download:(id)sender {
    if (!_bridge || !_panel.visible || self.busy || !self.available || !sender || sender!=_approval) return;
    int ticket=_ticket;
    NSAlert *alert=[NSAlert new];
    alert.messageText=_companions ? self.companionSummary :
        [NSString stringWithFormat:T("下载 PawCursor %@？","Download PawCursor %@?"),_version];
    NSString *action=_companions ?
        T("确认后将下载并安装这些伙伴。遇到未保存的搭配，将在结束编辑后刷新。","These companions will be downloaded and installed. Any open outfit edits can finish before the gallery refreshes.") :
        T("确认后将下载并验证安装包，再打开磁盘映像。请手动替换“应用程序”中的旧版。","The download will be verified and the disk image opened. Replace the app in Applications manually.");
    alert.informativeText=[NSString stringWithFormat:@"%@\n%@ · %@\n\n%@",_fileName,server(_source),self.downloadSize,action];
    [alert addButtonWithTitle:self.actionTitle];
    [alert addButtonWithTitle:T("取消","Cancel")].keyEquivalent=@"\033";
    [alert beginSheetModalForWindow:_panel completionHandler:^(NSModalResponse result) {
        if (result==NSAlertFirstButtonReturn && ticket==self->_ticket && !self->_stopped)
            [self start:PCDownload automatic:NO];
    }];
}
- (void)cancel:(id)sender {
    if (!_operation || _cancelled || !_bridge) return;
    _cancelled=YES;
    [self stopProgress];
    _state=PCCancelling;
    _bridge(PCCancelUpdate,_source,PCMacDMG,_ticket,NULL,0);
    [self render];
}
- (void)later:(id)sender { [self stopProgress]; [_panel orderOut:nil]; }
- (void)show {
    if (!_panel) {
        _panel=[[NSPanel alloc] initWithContentRect:F(0,0,512,433)
            styleMask:NSWindowStyleMaskTitled|NSWindowStyleMaskClosable
            backing:NSBackingStoreBuffered defer:NO];
        _panel.releasedWhenClosed=NO;
        _panel.delegate=self;
        _panel.hidesOnDeactivate=NO;
        _panel.contentView=[[PCPage alloc] initWithFrame:F(0,0,512,433)];
        [_panel center];
    }
    _offered=YES;
    if (!_panel.attachedSheet) [self render];
    if (!_model.testing) [NSApp activate];
    [_panel makeKeyAndOrderFront:nil];
}
- (void)offerOnOpen {
    // A silent check only marks the menu bar. Show its offer on the next
    // deliberate visit to Studio, never on top of another app.
    if (self.available && !_offered && _model.automaticUpdates) [self show];
}
- (void)render {
    if (!_panel) return;
    NSView *root=_panel.contentView;
    [_progress stopAnimation:nil]; _progress=nil;
    root.subviews=@[];
    _approval=nil;
    _panel.title=T("PawCursor 更新","PawCursor Updates");
    NSImageView *icon=[NSImageView imageViewWithImage:[_model image:@"AppIcon"]];
    icon.frame=F(18,14,52,52);
    icon.imageScaling=NSImageScaleProportionallyUpOrDown;
    [root addSubview:icon];
    PCLabel(root,F(79,18,185,24),@"PawCursor",18,NSFontWeightSemibold);
    note(root,F(79,45,182,20),[NSString stringWithFormat:T("当前版本 %@","Version %@"),PCAppVersion()]);
    NSString *automatic=T("每天自动检查","Check daily");
    NSTextField *label=PCLabel(root,F(289,30,134,21),automatic,13,NSFontWeightMedium);
    label.alignment=NSTextAlignmentRight;
    NSSwitch *toggle=[[NSSwitch alloc] initWithFrame:F(438,24,48,30)];
    toggle.state=_model.automaticUpdates ? NSControlStateValueOn : NSControlStateValueOff;
    toggle.target=self; toggle.action=@selector(automatic:); toggle.tag=0;
    toggle.accessibilityLabel=automatic;
    [root addSubview:toggle];
    PCLine(root,22,78,468);
    NSString *scope=T("检查项目","Check for");
    PCLabel(root,F(24,98,114,23),scope,13,NSFontWeightMedium);
    NSSegmentedControl *kinds=[NSSegmentedControl segmentedControlWithLabels:
        @[T("主程序","App"),T("小伙伴","Companions")] trackingMode:NSSegmentSwitchTrackingSelectOne
        target:self action:@selector(scope:)];
    kinds.frame=F(145,91,345,32);
    kinds.tag=0;
    kinds.selectedSegment=_companions ? 1 : 0;
    kinds.enabled=!_operation;
    kinds.accessibilityLabel=scope;
    [root addSubview:kinds];
    NSString *source=T("更新来源","Update source");
    PCLabel(root,F(24,140,114,23),source,13,NSFontWeightMedium);
    NSSegmentedControl *sources=[NSSegmentedControl segmentedControlWithLabels:
        @[T("自动","Automatic"),@"Gitee",@"GitHub"] trackingMode:NSSegmentSwitchTrackingSelectOne
        target:self action:@selector(source:)];
    sources.frame=F(145,133,345,32);
    sources.selectedSegment=_model.updateSource;
    sources.enabled=!_operation; sources.tag=0;
    sources.accessibilityLabel=source;
    [root addSubview:sources];
    NSString *chosen=server(self.preferred);
    NSString *reason=_model.updateSource==PCSourceAuto ?
        [NSString stringWithFormat:T("根据系统地区优先使用 %@，连接失败时自动尝试另一来源。",
            "Your system region selects %@ first. If it fails, the other source is tried."),chosen] :
        [NSString stringWithFormat:T("优先使用 %@，连接失败时自动尝试另一来源。",
            "%@ is preferred. If it fails, the other source is tried."),chosen];
    note(root,F(24,171,466,35),reason);
    PCLine(root,22,211,468);
    NSString *title=_companions ? T("检查伙伴更新和新伙伴","Check for updates and new companions") :
        T("检查 PawCursor 新版本","Check for an app update");
    NSString *detail=_companions ?
        T("每天只检查已安装的伙伴。手动检查还会查找新伙伴，确认后才会下载并安装。",
          "Daily checks include installed companions. A manual check also looks for new ones. Downloads require your approval.") :
        T("每天自动检查主程序和已安装的伙伴。经你确认后才会下载安装包。",
          "Daily checks cover the app and installed companions. A download requires your approval.");
    switch (_state) {
        case PCWaiting: break;
        case PCChecking:
            title=_operation==PCCheck ? T("正在检查主程序和伙伴…","Checking the app and companions…") :
                (_companions ? T("正在检查伙伴更新…","Checking for companion updates…") :
                T("正在检查主程序更新…","Checking for an app update…"));
            detail=T("你可以关闭这个窗口，继续使用 PawCursor。","You can close this window and keep using PawCursor.");
            break;
        case PCUpToDate:
            title=_automatic ? T("未发现可用更新","No updates found") :
                (_companions ? T("没有可用的伙伴更新或新伙伴","No new companions or updates") :
                    T("PawCursor 已是最新版本","PawCursor is up to date"));
            detail=[NSString stringWithFormat:T("已通过 %@ 完成检查。","Checked via %@."),server(_source)];
            break;
        case PCReady:
            if (_companions) {
                title=self.companionSummary;
                detail=[NSString stringWithFormat:@"%@ · %@\n%@",server(_source),self.downloadSize,_fileName];
            } else {
                title=[NSString stringWithFormat:T("发现新版本 %@","Version %@ is available"),_version];
                detail=[NSString stringWithFormat:T("将从 %@ 下载并验证安装包（%@）。打开磁盘映像后，请先退出 PawCursor，再将新版拖入“应用程序”替换旧版。",
                    "Download and verify the disk image from %@ (%@). When it opens, quit PawCursor and drag the new app to Applications to replace the old one."),server(_source),self.downloadSize];
            }
            break;
        case PCDownloading:
            title=_companions ? T("正在下载并安装伙伴…","Downloading and installing companions…") :
                [NSString stringWithFormat:T("正在下载并验证 %@…","Downloading and verifying %@…"),_version];
            detail=_companions ? _fileName : T("完成后由系统打开磁盘映像。","macOS will open the disk image after verification.");
            break;
        case PCInstalled:
            title=T("伙伴已安装","Companions installed");
            detail=T("伙伴列表会自动刷新。如果你正在编辑搭配，结束编辑后即可看到更新。",
                     "The gallery refreshes automatically. If you’re editing an outfit, finish your edits to see the update.");
            break;
        case PCOpening:
            title=T("安装包已验证，正在打开","Verified disk image opened");
            detail=T("请从菜单栏退出 PawCursor，再把新版拖入“应用程序”并选择“替换”。",
                "Quit PawCursor from the menu bar, then drag the new app to Applications and choose Replace.");
            break;
        case PCCheckFailed:
            title=T("暂时无法检查更新","Couldn’t check for updates");
            detail=T("当前版本可继续离线使用。请检查网络或更换更新来源后重试。",
                "PawCursor still works offline. Check your connection or change sources, then try again.");
            break;
        case PCDownloadFailed:
            title=T("未能下载或验证安装包","Download or verification failed");
            detail=T("请重新检查更新，确认来源和内容后再试。",
                "Check again to review the source and contents before retrying.");
            break;
        case PCOpenFailed:
            title=T("无法打开磁盘映像","Couldn’t open the disk image");
            detail=T("请检查磁盘空间，重新检查更新后再试。","Check your disk space, then check for updates again.");
            break;
        case PCCancelling:
            title=T("正在取消…","Cancelling…"); detail=@""; break;
        case PCCancelled:
            title=T("已取消","Cancelled"); detail=T("如需重试，请重新检查更新。","Check again before retrying."); break;
    }
    PCLabel(root,F(24,225,464,26),title,16,NSFontWeightSemibold);
    note(root,F(24,255,464,52),detail);
    if (_appHint) {
        NSString *hint=_companions ?
            T("主程序也有更新，可在“主程序”中查看。","An app update is also available. Select App to check it.") :
            T("主程序有可用更新。","An app update is available.");
        PCLabel(root,F(24,307,464,22),hint,12,NSFontWeightMedium);
    }
    if (_operation==PCDownload && !_cancelled) {
        _progress=[[NSProgressIndicator alloc] initWithFrame:F(24,339,464,13)];
        _progress.minValue=0; _progress.maxValue=100;
        _progress.indeterminate=YES;
        [root addSubview:_progress];
        [self watchProgress];
    } else if (_lastAttempt>0 || _model.lastUpdateCheck>0) {
        NSTimeInterval time=_lastAttempt ?: _model.lastUpdateCheck;
        NSString *date=[NSDateFormatter localizedStringFromDate:[NSDate dateWithTimeIntervalSince1970:time]
            dateStyle:NSDateFormatterShortStyle timeStyle:NSDateFormatterShortStyle];
        NSString *label=_lastAttempt && !_automatic ? T("上次检查  %@","Last check  %@") :
            T("上次自动检查  %@","Last automatic check  %@");
        note(root,F(24,339,464,20),[NSString stringWithFormat:label,date]);
    }
    PCLine(root,22,370,468);
    BOOL ready=self.available && !_operation;
    PCChoice *close=PCButton(root,F(20,380,105,40),ready ? T("稍后","Later") : T("关闭","Close"),
        PCQuiet,self,@selector(later:),0);
    close.keyEquivalent=@"\033";
    if (_operation) {
        PCButton(root,F(333,380,158,40),T("取消","Cancel"),PCQuiet,self,@selector(cancel:),0).enabled=!_cancelled;
    } else {
        NSString *checkTitle=ready && _companions ? T("检查所有伙伴","Check all") : T("立即检查","Check now");
        PCChoice *check=PCButton(root,F(ready?139:333,380,158,40),checkTitle,
            ready ? PCQuiet : PCPrimary,self,@selector(checkNow:),0);
        check.enabled=_bridge!=NULL;
        if (ready) {
            _approval=PCButton(root,F(306,380,185,40),self.actionTitle,PCPrimary,self,@selector(download:),0);
            _approval.enabled=_bridge!=NULL;
        }
    }
}
@end
#endif
