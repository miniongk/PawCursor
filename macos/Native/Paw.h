#include <stddef.h>
#include "../../native/PawHost.h"
#import <AppKit/AppKit.h>
#import <QuartzCore/QuartzCore.h>

// Keep this ABI in sync with Engine/Simulation.cs. Everything lives on the
// AppKit main thread. pixels is borrowed until the next call to PawTick.
typedef struct {
    double width, height, scale, x, y, delta, pinX, pinY;
    int32_t kind, model, size, spot, flags, buttons, scroll, action, toy, volume;
    int32_t display, left, top, foreground;
    // 13 integers per actor (print, hair, hat, collar, nine ARGB channels).
    // Five Balls sends five consecutive looks, solo actors only use the first.
    int32_t look[65];
} Tick;

typedef struct {
    const void *pixels;
    double left, top, width, height;
    int32_t pixelWidth, pixelHeight, stride;
} ImagePlane;

typedef struct {
    ImagePlane front, back;
    double alpha;
    int32_t sounds, rest, holding, samples, sampleTenths, sampleState;
    const uint8_t *wav; // Borrowed until the next PawTick, just like the image planes.
    int32_t wavLength;
} DisplayFrame;

enum { PCStage=1, PCReset=2, PCInside=4, PCGrab=8, PCPlay=16, PCDrag=32, PCReduce=64,
       PCNoPointer=128, PCMenu=256, PCHeld=512, PCDistance=1024, PCSample=4096,
       PCPrecision=8192, PCHideOutline=16384, PCHasLook=32768, PCTextCursor=65536, PCPolicy=131072,
       PCAllowOverlap=1<<21, PCYarnEnabled=1<<22, PCShapeUnavailable=1<<23, PCReservedArea=1<<24 };
int PCClassifyPointer(NSCursor *shape);
enum { PCStopVoice=1<<16, PCPlayVoice=1<<17, PCTestSound=99 };
_Static_assert(sizeof(Tick)==384 && sizeof(DisplayFrame)==160 &&
    offsetof(Tick,look)==120 && offsetof(DisplayFrame,wav)==144, "scene layout");
enum { PCSmart=0, PCCustom=5, PCPlayful=6, PCClassicFollow=7 };
typedef PawSceneStep PawTick;
#ifdef PAW_PACKS
#include "../../native/StudioBridge.h"
_Static_assert(sizeof(StudioIO)==8376 && offsetof(StudioIO,text)==184,"Studio callback layout");
// UTF-8 paths and keys. The caller owns the entire 8192-byte output buffer.
typedef int (*PawPacks)(int op, const char *path, char *out, int capacity);
// Checks and approved downloads run on a utility queue. Only progress and
// cancellation call this bridge from the AppKit thread.
typedef int (*PawUpdate)(int operation, int source, int package, int ticket,
                         uint8_t *json, int capacity);
enum { PCSourceAuto=0, PCSourceGitee=1, PCSourceGitHub=2 };
NSString *PCAppVersion(void);
enum { PCPoll, PCCommit, PCAbort, PCImport, PCFolder, PCShutdown };
enum { PCFirstPack=89, PCLimit=256 };

@class PCPick;
@interface PCPackCatalog : NSObject
@property (nonatomic, readonly) NSDictionary *data;
@property (nonatomic, readonly) NSDictionary<NSString *,NSNumber *> *ids;
@property (nonatomic, readonly) NSUInteger stockCount;
+ (instancetype)readDirectory:(NSString *)folder;
- (NSImage *)thumbnail:(NSString *)name;
- (PCPick *)previewForKey:(NSString *)key;
@end
#endif
enum { PCCat, PCBubu, PCBalls, PCDuo };

@interface PCPick : NSObject <NSCopying>
@property (nonatomic) NSInteger kind, index, size, place;
#ifdef PAW_PACKS
@property (nonatomic, copy) NSString *packKey;
#endif
@property (nonatomic) double pinX, pinY;
@property (nonatomic) uint32_t display;
@property (nonatomic, readonly) NSInteger model;
@property (nonatomic, readonly) NSString *styleKey;
@property (nonatomic, readonly) BOOL group, figure, fixed;
@property (nonatomic, readonly) int spot;
@property (nonatomic, readonly) NSDictionary *values;
+ (instancetype)load:(NSDictionary *)values kind:(NSInteger)kind;
@end

@interface PCModel : NSObject
@property (nonatomic, readonly) NSDictionary *data;
@property (nonatomic, readonly) NSDictionary *words;
@property (nonatomic, readonly) NSArray<PCPick *> *slots;
@property (nonatomic, readonly) PCPick *live, *previous;
@property (nonatomic, readonly) NSMutableArray<NSNumber *> *levels;
@property (nonatomic, readonly) BOOL testing, firstLaunch;
@property (nonatomic) BOOL paused, muted, yarn, trail, play, shortcut, hotkeyAvailable;
@property (nonatomic) NSInteger language, toy, distance;
@property (nonatomic) BOOL reduced, findSpace, outline, keepClear;
@property (nonatomic) NSInteger pointerPolicy;
@property (nonatomic, readonly) NSDictionary<NSString *,NSArray<NSNumber *> *> *outfits;
@property (nonatomic) int samples, sampleTenths, sampleState;
@property (nonatomic) NSImage *custom;
- (instancetype)initForTest:(BOOL)testing;
- (instancetype)initForTest:(BOOL)testing values:(NSDictionary *)values;
#ifdef PAW_PACKS
@property (nonatomic, readonly) PCPackCatalog *catalog;
@property (nonatomic) BOOL automaticUpdates;
@property (nonatomic) NSInteger updateSource;
@property (nonatomic) NSTimeInterval lastUpdateCheck;
- (NSInteger)sourceForRegion:(NSString *)region;
- (NSTimeInterval)nextCheckDelay:(NSTimeInterval)time;
- (instancetype)initForTest:(BOOL)testing catalog:(PCPackCatalog *)catalog;
- (instancetype)initForTest:(BOOL)testing values:(NSDictionary *)values catalog:(PCPackCatalog *)catalog;
- (void)useCatalog:(PCPackCatalog *)catalog;
- (void)resolve:(PCPick *)pick;
- (void)choose:(NSInteger)index forPick:(PCPick *)pick;
#endif
- (NSDictionary *)values;
- (void)save;
- (void)select:(PCPick *)pick;
- (void)select:(PCPick *)pick outfits:(NSDictionary *)outfits;
- (NSDictionary *)style:(PCPick *)pick;
- (NSArray<NSNumber *> *)appearance:(PCPick *)pick;
- (NSString *)titleForGroup:(NSDictionary *)group;
- (NSString *)local:(NSString *)pipe;
- (NSArray<NSString *> *)names:(NSInteger)kind;
- (NSString *)name:(PCPick *)pick;
- (NSImage *)image:(NSString *)baseName;
- (NSImage *)thumb:(PCPick *)pick;
- (NSImage *)toyImage:(NSInteger)index;
- (BOOL)importPNG:(NSURL *)url;
- (NSInteger)gain:(NSInteger)kind;
@end

@interface PCSound : NSObject
@property (nonatomic, readonly) NSUInteger loaded, triggered, decodedVoices;
#ifdef PAW_PACKS
@property (nonatomic, readonly) NSData *voiceData;
#endif
- (instancetype)initWithNames:(NSArray *)names;
- (void)playFrame:(const DisplayFrame *)frame gain:(NSInteger)gain;
- (void)stop;
@end

@interface PCCanvas : NSView
@property (nonatomic) NSImage *picture, *toy;
@property (nonatomic) NSPoint cursor;
@property (nonatomic) BOOL stage, showTrail;
@property (nonatomic) NSInteger kind;
@property (nonatomic, copy) void (^input)(NSInteger press, NSInteger scroll);
- (BOOL)paint:(ImagePlane)frame;
- (void)clearTrail;
- (void)shiftTrail:(NSPoint)offset;
@end

@interface PCOverlay : NSPanel
@property (nonatomic, readonly) PCCanvas *canvas;
- (void)displayAt:(NSRect)rect opacity:(double)opacity;
@end

@protocol PCStudioHost
- (void)changed;
- (void)apply:(PCPick *)pick;
- (void)dismiss;
- (void)playAction:(NSInteger)action;
- (void)react:(NSInteger)buttons scroll:(NSInteger)scroll;
- (void)togglePause;
#ifdef PAW_PACKS
- (void)openUpdates;
#endif
@end

@interface PCStudio : NSObject <NSWindowDelegate>
@property (nonatomic, readonly) NSWindow *window;
@property (nonatomic, readonly) PCCanvas *stage;
@property (nonatomic, readonly) PCPick *draft;
@property (nonatomic, readonly) NSDictionary<NSString *,NSArray<NSNumber *> *> *draftOutfits;
@property (nonatomic, readonly) NSArray<NSNumber *> *appearance;
- (NSArray<NSNumber *> *)previewAppearance;
@property (nonatomic, readonly) PCModel *model;
@property (nonatomic, readonly) NSInteger tab;
@property (nonatomic, weak) id<PCStudioHost> host;
- (instancetype)initWithModel:(PCModel *)model;
- (void)show;
- (void)close;
- (void)refresh;
- (void)family:(NSInteger)kind;
- (void)page:(NSInteger)tab;
- (void)look:(NSInteger)index;
- (void)cancelPin;
- (void)pin;
#ifdef PAW_PACKS
@property (nonatomic, readonly) BOOL catalogBusy;
@property (nonatomic) BOOL updateAvailable;
- (void)catalogChanged;
- (BOOL)previewPack:(NSString *)key;
#endif
@end

NSImage *PCSymbol(NSString *name, CGFloat size);
NSUInteger PCButtons(NSUInteger bits, NSEventModifierFlags flags);
typedef struct { double fraction, at; } PCWheel;
int PCScrollDelta(PCWheel *wheel, double x, double y, BOOL precise, BOOL momentum, double now);
int PCScrollEvent(PCWheel *wheel, NSEvent *event);
uint32_t PCScreenID(NSScreen *screen);
NSScreen *PCScreen(NSPoint point, uint32_t fixedDisplay);
NSPoint PCLocal(NSPoint point, NSRect screen);
BOOL PCSnapshot(NSView *view, NSString *filename);
BOOL PCPaintSpace(CGImageRef frame, int width, int height, uint32_t *pixels);
