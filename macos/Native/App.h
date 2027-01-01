#import "Paw.h"

#ifdef PAW_PACKS
@interface PCUpdates : NSObject <NSWindowDelegate>
@property (nonatomic, readonly) NSPanel *panel;
@property (nonatomic, readonly) BOOL available, companions, appAvailable, busy;
@property (nonatomic, copy) void (^availabilityChanged)(BOOL);
- (instancetype)initWithModel:(PCModel *)model bridge:(PawUpdate)bridge;
- (void)schedule;
- (void)setSuspended:(BOOL)suspended;
- (void)configureAutomatic:(BOOL)enabled source:(NSInteger)source;
- (void)show;
- (void)checkCompanions:(BOOL)companions;
- (void)offerOnOpen;
- (void)stop;
@end

@class PCApp;
@interface PCHome : NSObject <NSWindowDelegate,NSTextFieldDelegate>
@property (nonatomic, readonly) BOOL visible, parked, failed;
@property (nonatomic, readonly) CFTimeInterval nextWake;
@property (nonatomic, readonly) NSWindow *window;
- (instancetype)initWithApp:(PCApp *)app bridge:(StudioCallback)call;
- (void)open;
- (void)close;
- (void)requestClose;
- (void)park;
- (void)sync;
- (void)suspend;
- (void)tick:(CFTimeInterval)now blocked:(BOOL)blocked;
- (BOOL)verify;
@end
#endif

@interface PCApp : NSObject <NSApplicationDelegate,PCStudioHost,NSMenuDelegate>
@property (nonatomic) PawTick next;
#ifdef PAW_PACKS
@property (nonatomic) PawPacks packs;
@property (nonatomic) PawUpdate update;
@property (nonatomic) StudioCallback studioCall;
@property (nonatomic, readonly) PCHome *home;
- (void)openEditor;
- (void)homeClosed;
@property (nonatomic, readonly) PCUpdates *updates;
- (BOOL)pollPackages;
- (BOOL)importPack:(NSString *)path;
- (NSString *)companionDirectory;
#endif
@property (nonatomic) BOOL testing;
@property (nonatomic) int result;
@property (nonatomic, readonly) PCModel *model;
@property (nonatomic, readonly) PCSound *sound;
@property (nonatomic, readonly) PCStudio *studio;
@property (nonatomic, readonly) PCOverlay *pet, *rear, *accessory;
@property (nonatomic, readonly) NSStatusItem *item;
@property (nonatomic, readonly) NSInteger frames;
@property (nonatomic, readonly) NSUInteger timerTicks;
@property (nonatomic, readonly) CFTimeInterval timerSpan;
- (void)open;
- (void)flipStudio;
- (void)wakeFrame;
- (void)drawAt:(CFTimeInterval)now;
- (BOOL)verifyScheduling;
- (void)finishTest:(int)result;
@end

@interface PCApp (Smoke)
- (void)smoke;
- (void)smokeDesktop;
@end
