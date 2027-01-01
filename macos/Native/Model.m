#import "Paw.h"
#import <AVFoundation/AVFoundation.h>
#import <ImageIO/ImageIO.h>
#import <UniformTypeIdentifiers/UniformTypeIdentifiers.h>

#ifdef PAW_PACKS
#include <errno.h>
#include <fcntl.h>
#include <sys/stat.h>
#include <unistd.h>

NSString *PCAppVersion(void) {
    NSString *version=[NSBundle.mainBundle objectForInfoDictionaryKey:@"CFBundleShortVersionString"];
    return version.length ? version : @"2.7.0";
}
#endif

static const NSInteger counts[] = {89,23,16,1};
static NSInteger integer(id value, NSInteger low, NSInteger high, NSInteger fallback) {
    if (![value isKindOfClass:NSNumber.class]) return fallback;
    NSInteger v = [value integerValue];
    return v < low || v > high ? fallback : v;
}
static double pinFraction(id value) {
    if (![value isKindOfClass:NSNumber.class]) return .5;
    double x=[value doubleValue];
    return isfinite(x) ? fmin(1,fmax(0,x)) : .5;
}

// Saved overrides travel independently of the four placement slots. Ignore
// invalid or retired entries, retaining every other preference on upgrade.
static BOOL validAppearance(id entry, NSDictionary *style) {
    if (!style || ![entry isKindOfClass:NSArray.class] || [entry count]!=13) return NO;
    NSArray<NSNumber *> *v=entry;
    if (![style[@"patterns"] containsObject:v[0]] ||
        integer(v[1],0,[style[@"hair"] boolValue] ? 1 : 0,-1)<0 ||
        integer(v[2],0,4,-1)<0 || integer(v[3],0,4,-1)<0) return NO;
    for (NSUInteger i=4;i<13;i++) {
        if (![v[i] isKindOfClass:NSNumber.class]) return NO;
        int64_t c=v[i].longLongValue;
        if (c!=0 && (c < -16777216 || c > -1)) return NO;
    }
    return YES;
}

#ifdef PAW_PACKS
static BOOL packKey(id value) {
    if (![value isKindOfClass:NSString.class] || [value length]<3 || [value length]>49) return NO;
    NSCharacterSet *allowed=[NSCharacterSet characterSetWithCharactersInString:@"abcdefghijklmnopqrstuvwxyz0123456789.-"];
    return [value rangeOfCharacterFromSet:allowed.invertedSet].location==NSNotFound &&
        [[value componentsSeparatedByString:@"."] count]==2 && ![value hasPrefix:@"."] && ![value hasSuffix:@"."];
}
static BOOL storedLook(id entry) {
    // Offline packs have no active style to compare against. Check the record
    // shape now, then check the template's allowed patterns upon reinstall.
    return validAppearance(entry,@{@"patterns":@[@0,@1,@2,@3,@4,@6,@7,@8,@9,@10,@11,@12,@13,@14,@15,@16],
                                   @"hair":@YES});
}
static BOOL catalogStyle(NSDictionary *style, NSInteger styleID) {
    if (![style isKindOfClass:NSDictionary.class] ||
        ![style[@"patterns"] isKindOfClass:NSArray.class] || [style[@"patterns"] count]>17 ||
        ![style[@"palette"] isKindOfClass:NSArray.class] || [style[@"palette"] count]!=9 ||
        ![style[@"parts"] isKindOfClass:NSArray.class] || ![style[@"parts"] count] || [style[@"parts"] count]>9 ||
        !validAppearance(style[@"look"],style)) return NO;
    for (id colour in style[@"palette"]) if (![colour isKindOfClass:NSNumber.class]) return NO;
    for (id part in style[@"parts"]) if (integer(part,0,8,-1)<0) return NO;
    for (id print in style[@"patterns"]) {
        NSInteger code=integer(print,0,113,-1);
        if (code<0 || (code==5 && styleID!=2)) return NO;
    }
    return YES;
}
// The bridge keeps this private directory alive until the next successful
// commit. Only fixed or locally generated single-component names reach openat.
static NSData *readGenerated(NSString *root, NSString *file, NSUInteger limit) {
    int dir=open(root.fileSystemRepresentation,O_RDONLY|O_DIRECTORY|O_NOFOLLOW|O_CLOEXEC);
    if (dir<0) return nil;
    int fd=openat(dir,file.fileSystemRepresentation,O_RDONLY|O_NOFOLLOW|O_NONBLOCK|O_CLOEXEC);
    close(dir);
    if (fd<0) return nil;
    @try {
        struct stat info;
        if (fstat(fd,&info)!=0 || !S_ISREG(info.st_mode) || info.st_nlink!=1 ||
            info.st_size<=0 || (uint64_t)info.st_size>limit) return nil;
        NSMutableData *data=[NSMutableData dataWithLength:(NSUInteger)info.st_size];
        uint8_t *bytes=data.mutableBytes;
        for (NSUInteger offset=0;offset<data.length;) {
            ssize_t n=read(fd,bytes+offset,data.length-offset);
            if (n<0 && errno==EINTR) continue;
            if (n<=0) return nil;
            offset+=(NSUInteger)n;
        }
        return data;
    } @finally { close(fd); }
}
static NSImage *readPortrait(NSString *folder, NSString *name) {
    NSData *png=readGenerated(folder,name,2*1024*1024);
    if (!png.length) return nil;
    CGImageSourceRef src=CGImageSourceCreateWithData((__bridge CFDataRef)png,NULL);
    if (!src) return nil;
    @try {
        CFStringRef type=CGImageSourceGetType(src);
        if (!type || !CFEqual(type,(__bridge CFStringRef)UTTypePNG.identifier) ||
            CGImageSourceGetCount(src)!=1) return nil;
        NSDictionary *meta=(__bridge_transfer NSDictionary *)CGImageSourceCopyPropertiesAtIndex(src,0,NULL);
        NSInteger width=integer(meta[(__bridge NSString *)kCGImagePropertyPixelWidth],1,1024,0);
        NSInteger height=integer(meta[(__bridge NSString *)kCGImagePropertyPixelHeight],1,1024,0);
        if (!width || !height) return nil;
        CGImageRef frame=CGImageSourceCreateImageAtIndex(src,0,NULL);
        if (!frame) return nil;
        NSImage *image=nil;
        if (CGImageSourceGetStatusAtIndex(src,0)==kCGImageStatusComplete)
            image=[[NSImage alloc] initWithCGImage:frame size:NSMakeSize(width,height)];
        CGImageRelease(frame);
        return image.valid ? image : nil;
    } @finally { CFRelease(src); }
}
static NSString *portraitName(NSInteger kind, NSInteger model) {
    return [NSString stringWithFormat:@"partner-%ld-%ld",(long)kind,(long)model];
}
@implementation PCPackCatalog {
    NSString *_folder;
    NSDictionary<NSString *,NSString *> *_files;
    NSDictionary<NSString *,PCPick *> *_stock;
    NSMapTable<NSString *,NSImage *> *_visible;
}
- (NSUInteger)stockCount { return _stock.count; }
- (NSImage *)thumbnail:(NSString *)name {
    NSString *file=_files[name];
    if (!file) return nil;
    NSImage *image=[_visible objectForKey:name];
    if (!image) {
        image=readPortrait(_folder,file);
        if (image) [_visible setObject:image forKey:name];
    }
    return image;
}
- (PCPick *)previewForKey:(NSString *)key {
    if (!key.length) return nil;
    NSNumber *index=_ids[key];
    if (!index) return [_stock[key] copy];
    PCPick *pick=[PCPick new];
    pick.kind=PCCat; pick.index=index.integerValue; pick.packKey=key;
    return pick;
}
+ (NSDictionary *)stockIndex:(NSArray *)views styles:(NSDictionary *)styles files:(NSMutableDictionary *)files {
    // Recreate the allowlist from real picker slots, including the gaps for
    // Bubu expression plates. Untrusted strings are never used as paths.
    if (![views isKindOfClass:NSArray.class] || views.count>(NSUInteger)(counts[0]+counts[1]+counts[2])) return nil;
    NSMutableDictionary *stock=[NSMutableDictionary dictionary];
    if (views.count) {
        for (id entry in views) if (![entry isKindOfClass:NSString.class]) return nil;
        NSSet *wanted=[NSSet setWithArray:views];
        NSUInteger matched=0;
        BOOL group=NO, member=NO;
        for (NSInteger k=PCCat;k<=PCBalls;k++) {
            PCPick *sample=[PCPick new];
            sample.kind=k;
            for (NSInteger i=0;i<counts[k];i++) {
                sample.index=i;
                NSString *name=portraitName(k,sample.model);
                NSString *file=[name stringByAppendingString:@".png"];
                if (![wanted containsObject:file]) continue;
                matched++;
                files[name]=file;
                if (sample.group) { group=YES; continue; }
                if (k==PCBalls && sample.model<30) member=YES;
                if (!catalogStyle(styles[sample.styleKey],sample.styleKey.integerValue)) return nil;
                NSString *key=[@"stock.slot-" stringByAppendingString:sample.styleKey];
                stock[key]=[sample copy];
            }
        }
        if (matched!=views.count || group!=member) return nil;
    }
    return [stock copy];
}
+ (instancetype)readDirectory:(NSString *)folder {
    if (!folder.isAbsolutePath) return nil;
    NSData *json=readGenerated(folder,@"Catalog.json",16*1024*1024);
    if (!json.length) return nil;
    NSDictionary *data=[NSJSONSerialization JSONObjectWithData:json options:0 error:NULL];
    if (![data isKindOfClass:NSDictionary.class] || [data[@"locales"] count]!=5 ||
        [data[@"sounds"] count]!=16 || ![data[@"groups"] count] ||
        ![data[@"styles"] isKindOfClass:NSDictionary.class]) return nil;
    NSDictionary *keys=data[@"packKeys"] ?: @{};
    if (![keys isKindOfClass:NSDictionary.class] || keys.count>PCLimit-PCFirstPack) return nil;
    NSUInteger count=PCFirstPack+keys.count;
    for (NSDictionary *locale in data[@"locales"]) {
        if ([locale[@"cat"] count]!=count || [locale[@"petMoves"] count]!=count) return nil;
        for (NSUInteger i=0;i<count;i++) {
            if (![locale[@"cat"][i] isKindOfClass:NSString.class] || [locale[@"petMoves"][i] count]!=13)
                return nil;
        }
    }
    NSMutableIndexSet *members=[NSMutableIndexSet indexSet];
    for (NSDictionary *group in data[@"groups"]) {
        if (![group[@"key"] length] || ![group[@"lines"] count]) return nil;
        for (NSDictionary *line in group[@"lines"]) {
            if (![line[@"ids"] count]) return nil;
            for (NSNumber *number in line[@"ids"]) {
                NSInteger i=integer(number,0,(NSInteger)count-1,-1);
                if (i<0 || [members containsIndex:(NSUInteger)i]) return nil;
                [members addIndex:(NSUInteger)i];
            }
        }
    }
    if (members.count!=count) return nil;
    NSMutableDictionary *styles=[data[@"styles"] mutableCopy];
    NSMutableDictionary *ids=[NSMutableDictionary dictionary], *files=[NSMutableDictionary dictionary];
    for (NSUInteger i=0;i<count;i++) {
        NSString *address=@(i).stringValue;
        NSDictionary *style=styles[address];
        if (!catalogStyle(style,(NSInteger)i)) return nil;
        for (NSNumber *number in style[@"patterns"]) {
            NSUInteger code=number.unsignedIntegerValue;
            if ((code==17 && i!=6) || (code>=18 && (code-18)/8!=i)) return nil;
            for (NSDictionary *locale in data[@"locales"]) {
                NSArray *labels=locale[@"prints"];
                if (![labels isKindOfClass:NSArray.class] || code>=labels.count ||
                    ![labels[code] isKindOfClass:NSString.class] || ![labels[code] length]) return nil;
            }
        }
        if (i<PCFirstPack) continue;
        NSString *key=keys[address];
        if (!packKey(key) || [key hasPrefix:@"stock.slot-"] || ids[key]) return nil;
        NSString *name=portraitName(PCCat,(NSInteger)i);
        files[name]=[name stringByAppendingString:@".png"];
        ids[key]=@(i);
        // Studio drafts and undo stacks use the same stable address as disk.
        styles[[@"@" stringByAppendingString:key]]=style;
    }
    NSDictionary *stock=[self stockIndex:data[@"stockViews"] ?: @[] styles:styles files:files];
    if (!stock) return nil;
    // Validate every generated thumbnail before the renderer commits. Keep
    // paths and weak references only, never a permanent grid of decoded PNGs.
    for (NSString *name in files) @autoreleasepool {
        if (!readPortrait(folder,files[name])) return nil;
    }
    NSMutableDictionary *resolved=[data mutableCopy];
    resolved[@"styles"]=[styles copy];
    PCPackCatalog *catalog=[self new];
    catalog->_data=[resolved copy];
    catalog->_ids=[ids copy];
    catalog->_folder=[folder copy];
    catalog->_files=[files copy];
    catalog->_stock=stock;
    catalog->_visible=[NSMapTable strongToWeakObjectsMapTable];
    return catalog;
}
@end
#endif

@implementation PCPick
+ (instancetype)load:(NSDictionary *)v kind:(NSInteger)kind {
    if (![v isKindOfClass:NSDictionary.class]) v=nil;
    PCPick *p=[PCPick new];
    p.kind=kind;
    p.index=integer(v[@"index"],0,counts[kind]-1,kind==PCBalls ? 15 : 0);
#ifdef PAW_PACKS
    if (kind==PCCat && packKey(v[@"pack"])) {
        p.packKey=v[@"pack"];
        p.index=0;
    }
#endif
    p.size=integer(v[@"size"],0,2,1);
    p.place=integer(v[@"place"],PCSmart,PCClassicFollow,PCSmart);
    p.pinX=pinFraction(v[@"x"]);
    p.pinY=pinFraction(v[@"y"]);
    p.display=(uint32_t)integer(v[@"screen"],0,UINT32_MAX,0);
    return p;
}
- (NSInteger)model {
    if (_kind==PCBubu) return _index<2 ? _index : _index+2;
    if (_kind==PCBalls) return _index+25;
    return _index;
}
- (BOOL)figure { return _kind==PCBubu || _kind==PCBalls; }
- (NSString *)styleKey {
    if (_kind==PCDuo || self.group) return @"";
#ifdef PAW_PACKS
    if (_kind==PCCat && _index>=PCFirstPack && _packKey) return [@"@" stringByAppendingString:_packKey];
#endif
    return @(self.model + (self.figure ? 256 : 0)).stringValue;
}
- (BOOL)fixed { return _place>PCSmart && _place<=PCCustom; }
- (int)spot { return _place==PCClassicFollow ? -3 : _place==PCPlayful ? -2 : (int)_place-1; }
- (BOOL)group { return _kind==PCBalls && self.model==40; }
- (NSDictionary *)values {
#ifdef PAW_PACKS
    if (_kind==PCCat && _packKey)
        return @{@"kind":@(_kind),@"index":@0,@"pack":_packKey,@"size":@(_size),@"place":@(_place),
                 @"screen":@(_display),@"x":@(_pinX),@"y":@(_pinY)};
#endif
    return @{@"kind":@(_kind),@"index":@(_index),@"size":@(_size),@"place":@(_place),
             @"screen":@(_display),@"x":@(_pinX),@"y":@(_pinY)};
}
- (id)copyWithZone:(NSZone *)zone {
    PCPick *pick=[PCPick load:self.values kind:_kind];
#ifdef PAW_PACKS
    pick.index=_index;
#endif
    return pick;
}
@end

static NSInteger defaultLanguage(void) {
    for (NSString *tag in NSLocale.preferredLanguages) {
        if ([tag hasPrefix:@"zh"]) return [tag containsString:@"Hant"] || [tag containsString:@"HK"] ||
            [tag containsString:@"TW"] || [tag containsString:@"MO"] ? 1 : 0;
        if ([tag hasPrefix:@"ja"]) return 3;
        if ([tag hasPrefix:@"ko"]) return 4;
        if ([tag hasPrefix:@"en"]) return 2;
    }
    return 2;
}

@implementation PCModel {
    NSInteger _active;
    NSMutableDictionary<NSString *,NSImage *> *_images;
    // Let the gallery and menu own decoded portraits, as installed packs do.
    // Keeping every visited coat in the model retains it after Studio closes.
    NSMapTable<NSString *,NSImage *> *_portraits;
    NSData *_userPNG;
    NSArray<NSNumber *> *_previousLook;
#ifdef PAW_PACKS
    PCPick *_previous;
    NSDictionary *_offline;
    BOOL _previousDefault;
#endif
}
- (instancetype)initForTest:(BOOL)testing {
#ifdef PAW_PACKS
    return [self initForTest:testing catalog:nil];
}
- (instancetype)initForTest:(BOOL)testing catalog:(PCPackCatalog *)catalog {
    NSDictionary *v=testing ? nil : [NSUserDefaults.standardUserDefaults dictionaryForKey:@"Studio1"];
    return [self initForTest:testing values:v catalog:catalog];
#else
    NSDictionary *v=testing ? nil : [NSUserDefaults.standardUserDefaults dictionaryForKey:@"Studio1"];
    return [self initForTest:testing values:v];
#endif
}
- (instancetype)initForTest:(BOOL)testing values:(NSDictionary *)v {
#ifdef PAW_PACKS
    return [self initForTest:testing values:v catalog:nil];
}
- (instancetype)initForTest:(BOOL)testing values:(NSDictionary *)v catalog:(PCPackCatalog *)catalog {
#endif
    if ((self=[super init])) {
        _testing=testing;
#ifdef PAW_PACKS
        _catalog=catalog;
        if (catalog) _data=catalog.data;
        else {
#endif
        NSURL *file=[NSBundle.mainBundle URLForResource:@"Catalog" withExtension:@"json"];
        NSData *raw=file ? [NSData dataWithContentsOfURL:file] : nil;
        _data=raw ? [NSJSONSerialization JSONObjectWithData:raw options:0 error:nil] : nil;
        if ([_data[@"locales"] count]!=5 || [_data[@"sounds"] count]!=16 ||
            ![_data[@"groups"] count] || ![_data[@"styles"] count]) return nil;
        for (NSDictionary *locale in _data[@"locales"]) {
            if ([locale[@"cat"] count]!=(NSUInteger)counts[PCCat] ||
                [locale[@"petMoves"] count]!=(NSUInteger)counts[PCCat]) return nil;
        }
#ifdef PAW_PACKS
        }
        [self readOutfits:v[@"outfits"]];
#else
        NSMutableDictionary *saved=[NSMutableDictionary dictionary];
        if ([v[@"outfits"] isKindOfClass:NSDictionary.class]) {
            for (NSString *key in v[@"outfits"]) {
                NSArray *entry=v[@"outfits"][key];
                if (validAppearance(entry,_data[@"styles"][key])) saved[key]=[entry copy];
            }
        }
        _outfits=[saved copy];
#endif
        _images=[NSMutableDictionary dictionary];
        _portraits=[NSMapTable strongToWeakObjectsMapTable];
        _firstLaunch=!v;
        _language=integer(v[@"language"],0,4,testing ? 0 : defaultLanguage());
        _active=integer(v[@"active"],0,3,0);
        NSMutableArray *picks=[NSMutableArray array];
        _levels=[NSMutableArray array];
        for (NSInteger k=0;k<4;k++) {
            NSString *key=[NSString stringWithFormat:@"slot%ld",(long)k];
            [picks addObject:[PCPick load:v[key] kind:k]];
            NSString *level=[NSString stringWithFormat:@"gain%ld",(long)k];
            [_levels addObject:@(integer(v[level],0,100,35))];
        }
        _slots=picks;
#ifdef PAW_PACKS
        [self resolve:_slots[PCCat]];
#endif
        NSDictionary *last=v[@"last"];
        if ([last isKindOfClass:NSDictionary.class]) {
            NSInteger k=integer(last[@"kind"],0,3,-1);
            if (k>=0) _previous=[PCPick load:last kind:k];
#ifdef PAW_PACKS
            [self resolve:_previous];
            if (_previous.packKey && storedLook(v[@"lastLook"])) _previousLook=[v[@"lastLook"] copy];
            else
#endif
            if (_previous && validAppearance(v[@"lastLook"],[self style:_previous]))
                _previousLook=[v[@"lastLook"] copy];
#ifdef PAW_PACKS
            // Undoing a role change must follow a revised default, while an
            // explicitly customized look keeps its own colours and accessories.
            if (_previousLook && !_previous.packKey) {
                NSArray *baseline=[self style:_previous][@"look"];
                if (!v[@"lastDefault"] && _catalog.stockCount &&
                    [_catalog previewForKey:[@"stock.slot-" stringByAppendingString:_previous.styleKey]]) {
                    // Preferences written before stock revisions only stored
                    // the resolved look. Compare it to the bundled default once.
                    NSURL *url=[NSBundle.mainBundle URLForResource:@"Catalog" withExtension:@"json"];
                    NSData *raw=url ? [NSData dataWithContentsOfURL:url] : nil;
                    NSDictionary *base=raw ? [NSJSONSerialization JSONObjectWithData:raw options:0 error:NULL] : nil;
                    baseline=base[@"styles"][_previous.styleKey][@"look"];
                }
                _previousDefault=integer(v[@"lastDefault"],0,1,[_previousLook isEqual:baseline]);
                if (_previousDefault) _previousLook=[self style:_previous][@"look"];
            }
#endif
        }
        _muted=integer(v[@"mute"],0,1,0);
        _paused=integer(v[@"pause"],0,1,0);
        _play=integer(v[@"play"],0,1,1);
        _yarn=integer(v[@"yarn"],0,1,1);
        _trail=integer(v[@"trail"],0,1,1);
        _shortcut=integer(v[@"shortcut"],0,1,1);
        _reduced=integer(v[@"reduced"],0,1,0);
        _findSpace=integer(v[@"findSpace"],0,1,0);
    _keepClear=integer(v[@"keepClear"],0,1,1);
    _pointerPolicy=integer(v[@"pointerPolicy"],0,15,4);
    if ((_pointerPolicy&6)==6) _pointerPolicy=4;
        _outline=integer(v[@"outline"],0,1,1);
#ifdef PAW_PACKS
        _automaticUpdates=integer(v[@"automaticUpdates"],0,1,1);
        _updateSource=integer(v[@"updateSource"],PCSourceAuto,PCSourceGitHub,PCSourceAuto);
        id checked=v[@"lastUpdateCheck"];
        double stamp=[checked isKindOfClass:NSNumber.class] ? [checked doubleValue] : 0;
        _lastUpdateCheck=stamp>0 && isfinite(stamp) && stamp<=NSDate.date.timeIntervalSince1970+86400 ? stamp : 0;
#endif
        _distance=integer(v[@"distance"],0,2,0);
        _toy=integer(v[@"toy"],0,6,0);
        if ([v[@"png"] isKindOfClass:NSData.class]) {
            _userPNG=v[@"png"];
            _custom=[[NSImage alloc] initWithData:_userPNG];
        }
        if (_toy==6 && !_custom) _toy=0;
    }
    return self;
}
#ifdef PAW_PACKS
- (NSInteger)sourceForRegion:(NSString *)region {
    if (_updateSource!=PCSourceAuto) return _updateSource;
    return [region.uppercaseString isEqual:@"CN"] ? PCSourceGitee : PCSourceGitHub;
}
- (NSTimeInterval)nextCheckDelay:(NSTimeInterval)time {
    if (!_automaticUpdates) return -1;
    if (!_lastUpdateCheck) return 0;
    return fmax(0,fmin(86400,_lastUpdateCheck+86400-time));
}
- (PCPick *)previous {
    return _previous.packKey && !_previous.index ? nil : _previous;
}
- (void)resolve:(PCPick *)pick {
    if (pick.packKey) pick.index=_catalog.ids[pick.packKey].integerValue;
}
- (void)choose:(NSInteger)index forPick:(PCPick *)pick {
    pick.index=index;
    pick.packKey=pick.kind==PCCat ? _data[@"packKeys"][@(index).stringValue] : nil;
}
- (NSDictionary *)storedOutfits {
    if (!_offline.count) return _outfits;
    NSMutableDictionary *all=[_offline mutableCopy];
    [all addEntriesFromDictionary:_outfits];
    return all;
}
- (void)readOutfits:(NSDictionary *)all {
    NSMutableDictionary *saved=[NSMutableDictionary dictionary], *offline=[NSMutableDictionary dictionary];
    if ([all isKindOfClass:NSDictionary.class]) for (NSString *key in all) {
        if (![key isKindOfClass:NSString.class]) continue;
        BOOL external=[key hasPrefix:@"@"];
        if (!external && key.integerValue>=PCFirstPack && key.integerValue<PCLimit) continue;
        NSArray *entry=all[key];
        NSDictionary *style=_data[@"styles"][key];
        if (!external && [entry isKindOfClass:NSArray.class] && [entry count]==13) {
            NSInteger print=integer(entry[0],18,113,-1);
            if (print>=18 && (print-18)/8==key.integerValue && ![style[@"patterns"] containsObject:entry[0]]) {
                NSMutableArray *fallback=[entry mutableCopy];
                fallback[0]=@0;
                entry=fallback;
            }
        }
        if (validAppearance(entry,style)) saved[key]=[entry copy];
        else if (external && packKey([key substringFromIndex:1]) && storedLook(all[key]))
            offline[key]=[all[key] copy];
    }
    _outfits=[saved copy];
    _offline=[offline copy];
}
- (void)useCatalog:(PCPackCatalog *)catalog {
    NSDictionary *stored=[self storedOutfits];
    _catalog=catalog;
    _data=catalog.data;
    [self resolve:_slots[PCCat]];
    [self resolve:_previous];
    [self readOutfits:stored];
    if (_previousDefault) _previousLook=[self style:_previous][@"look"];
}
#endif
- (NSDictionary *)values {
    NSMutableDictionary *v=[@{@"language":@(_language),@"active":@(_active),@"mute":@(_muted),
        @"pause":@(_paused),@"yarn":@(_yarn),@"trail":@(_trail),@"toy":@(_toy),@"play":@(_play),
        @"shortcut":@(_shortcut),@"reduced":@(_reduced),@"findSpace":@(_findSpace),@"pointerPolicy":@(_pointerPolicy),@"keepClear":@(_keepClear),
        @"distance":@(_distance),@"outline":@(_outline),@"outfits":_outfits} mutableCopy];
#ifdef PAW_PACKS
    v[@"outfits"]=[self storedOutfits];
    v[@"automaticUpdates"]=@(_automaticUpdates);
    v[@"updateSource"]=@(_updateSource);
    v[@"lastUpdateCheck"]=@(_lastUpdateCheck);
    if (_previousLook && !_previous.packKey) v[@"lastDefault"]=@(_previousDefault);
#endif
    for (NSUInteger k=0;k<4;k++) {
        v[[NSString stringWithFormat:@"slot%lu",(unsigned long)k]]=_slots[k].values;
        v[[NSString stringWithFormat:@"gain%lu",(unsigned long)k]]=_levels[k];
    }
    if (_previous) v[@"last"]=_previous.values;
    if (_previousLook) v[@"lastLook"]=_previousLook;
    if (_userPNG) v[@"png"]=_userPNG;
    return v;
}
- (void)save {
    if (!_testing) [NSUserDefaults.standardUserDefaults setObject:self.values forKey:@"Studio1"];
}
- (PCPick *)live { return _slots[_active]; }
- (NSDictionary *)style:(PCPick *)pick { return _data[@"styles"][pick.styleKey]; }
- (NSArray<NSNumber *> *)appearance:(PCPick *)pick {
    return _outfits[pick.styleKey] ?: [self style:pick][@"look"];
}
- (NSString *)titleForGroup:(NSDictionary *)group {
    return group[_language<2 ? @"zh" : @"en"] ?: group[@"en"];
}
- (void)select:(PCPick *)pick {
    NSDictionary *next=_outfits;
    if (pick==_previous && _previousLook && validAppearance(_previousLook,[self style:pick])) {
        NSMutableDictionary *restored=[_outfits mutableCopy];
        BOOL defaults=[_previousLook isEqual:[self style:pick][@"look"]];
#ifdef PAW_PACKS
        if (!pick.packKey) defaults=_previousDefault;
#endif
        if (defaults) [restored removeObjectForKey:pick.styleKey];
        else restored[pick.styleKey]=_previousLook;
        next=restored;
    }
    [self select:pick outfits:next];
}
- (void)select:(PCPick *)pick outfits:(NSDictionary *)outfits {
    NSArray *before=[self appearance:self.live];
    NSArray *after=outfits[pick.styleKey] ?: [self style:pick][@"look"];
    BOOL changed=before!=after && ![before isEqual:after];
#ifdef PAW_PACKS
    // A revised default can happen to match an existing custom outfit.
    // Resetting this slot still changes what a future revision should do.
    if (!self.live.packKey && (_outfits[self.live.styleKey]!=nil)!=(outfits[pick.styleKey]!=nil)) changed=YES;
#endif
    if (![pick.values isEqual:self.live.values] || changed) {
#ifdef PAW_PACKS
        _previousDefault=before && !self.live.packKey && !_outfits[self.live.styleKey];
        // The fallback cat's look is never the absent companion's history.
        if (self.live.packKey && !self.live.index)
            before=_offline[[@"@" stringByAppendingString:self.live.packKey]];
#endif
        _previousLook=before;
        _previous=[self.live copy];
        _active=pick.kind;
        NSMutableArray *a=[_slots mutableCopy];
        a[_active]=[pick copy];
        _slots=a;
    }
    _outfits=[outfits copy];
#ifdef PAW_PACKS
    if (_offline.count) {
        NSMutableDictionary *left=[_offline mutableCopy];
        [left removeObjectsForKeys:_outfits.allKeys];
        _offline=[left copy];
    }
#endif
    _paused=NO;
    [self save];
}
- (NSDictionary *)words { return _data[@"locales"][_language]; }
- (NSString *)local:(NSString *)pipe {
    NSArray *strings=[pipe componentsSeparatedByString:@"|"];
    return strings.count==5 ? strings[_language] : strings.firstObject;
}
- (NSArray<NSString *> *)names:(NSInteger)kind {
    return self.words[@[@"cat",@"bubu",@"balls",@"duo"][kind]];
}
- (NSString *)name:(PCPick *)pick { return [self names:pick.kind][pick.index]; }
- (NSImage *)image:(NSString *)name {
#ifdef PAW_PACKS
    NSImage *revised=[_catalog thumbnail:name];
    if (revised) return revised;
#endif
    BOOL portrait=[name hasPrefix:@"partner-"];
    NSImage *img=portrait ? [_portraits objectForKey:name] : _images[name];
    if (!img) {
        NSURL *url=[NSBundle.mainBundle URLForResource:name withExtension:@"png"];
        if (url) img=[[NSImage alloc] initWithContentsOfURL:url];
        if (img && portrait) [_portraits setObject:img forKey:name];
        else if (img) _images[name]=img;
    }
    return img;
}
- (NSImage *)thumb:(PCPick *)pick {
#ifdef PAW_PACKS
    NSString *key=portraitName(pick.kind,pick.model);
#else
    NSString *key=[NSString stringWithFormat:@"partner-%ld-%ld",(long)pick.kind,(long)pick.model];
#endif
    if (pick.kind!=PCDuo) return [self image:key];
    NSImage *cat=nil, *bubu=nil;
#ifdef PAW_PACKS
    cat=[_catalog thumbnail:@"partner-0-6"];
    bubu=[_catalog thumbnail:@"partner-1-0"];
#endif
    BOOL transient=cat || bubu;
    NSImage *existing=transient ? nil : [_portraits objectForKey:key];
    if (existing) return existing;
    if (!cat) cat=[self image:@"partner-0-6"];
    if (!bubu) bubu=[self image:@"partner-1-0"];
    NSImage *duo=[NSImage imageWithSize:NSMakeSize(192,128) flipped:NO drawingHandler:^BOOL(NSRect r){
        [cat drawInRect:NSMakeRect(0,0,128,128)];
        [bubu drawInRect:NSMakeRect(93,0,99,99)];
        return YES;
    }];
    if (!transient) [_portraits setObject:duo forKey:key];
    return duo;
}
- (NSImage *)toyImage:(NSInteger)index {
    if (index==6 && _custom) return _custom;
    return [self image:[NSString stringWithFormat:@"toy-%ld",(long)index]];
}
- (BOOL)importPNG:(NSURL *)url {
    // Store a small local copy, never an alias to an external image.
    CGImageSourceRef src=CGImageSourceCreateWithURL((__bridge CFURLRef)url,NULL);
    if (!src) return NO;
    CGImageRef img=NULL;
    CFStringRef type=CGImageSourceGetType(src);
    if (type && CFEqual(type,(__bridge CFStringRef)UTTypePNG.identifier)) {
        NSDictionary *options=@{(__bridge NSString *)kCGImageSourceCreateThumbnailFromImageAlways:@YES,
            (__bridge NSString *)kCGImageSourceCreateThumbnailWithTransform:@YES,
            (__bridge NSString *)kCGImageSourceThumbnailMaxPixelSize:@128};
        img=CGImageSourceCreateThumbnailAtIndex(src,0,(__bridge CFDictionaryRef)options);
    }
    CFRelease(src);
    if (!img) return NO;
    NSBitmapImageRep *rep=[[NSBitmapImageRep alloc] initWithCGImage:img];
    CGImageRelease(img);
    NSData *png=[rep representationUsingType:NSBitmapImageFileTypePNG properties:@{}];
    NSImage *decoded=png ? [[NSImage alloc] initWithData:png] : nil;
    if (!decoded) return NO;
    _userPNG=png;
    _custom=decoded;
    _toy=6;
    [self save];
    return YES;
}
- (NSInteger)gain:(NSInteger)kind { return _muted ? 0 : _levels[kind].integerValue; }
@end

@implementation PCSound {
    NSMutableDictionary<NSNumber *,AVAudioPlayer *> *_bank;
    NSInteger _gain;
    AVAudioPlayer *_voice;
}
#ifdef PAW_PACKS
- (NSData *)voiceData { return _voice.data; }
#endif
- (instancetype)initWithNames:(NSArray *)names {
    if ((self=[super init])) {
        _bank=[NSMutableDictionary dictionary];
        _gain=-1;
        for (NSUInteger i=0;i<names.count;i++) {
            NSURL *url=[NSBundle.mainBundle URLForResource:names[i] withExtension:@"wav"];
            NSError *err=nil;
            AVAudioPlayer *player=url ? [[AVAudioPlayer alloc] initWithContentsOfURL:url error:&err] : nil;
            if (!player || player.duration<=0) {
                NSLog(@"Cannot load sound %@ (%@)",names[i],err);
                continue;
            }
            _bank[@(i)]=player;
            _loaded++;
        }
    }
    return self;
}
- (void)stop {
    [_voice stop]; _voice=nil;
    for (AVAudioPlayer *p in _bank.allValues) if (p.playing) [p stop];
}
- (void)playFrame:(const DisplayFrame *)frame gain:(NSInteger)gain {
    uint32_t bits=(uint32_t)frame->sounds;
    if (gain!=_gain) {
        _gain=gain;
        _voice.volume=gain/100.f;
        for (AVAudioPlayer *p in _bank.allValues) p.volume=gain/100.f;
        if (gain==0) [self stop];
    }
    if (!bits || gain==0) return;
    if (bits & PCStopVoice) {
        [_voice stop]; _voice=nil;
        for (NSNumber *k in @[@7,@9,@10]) [_bank[k] stop];
    }
    if ((bits & PCPlayVoice) && frame->wav && frame->wavLength>44 && frame->wavLength<=8*1024*1024) {
        // The renderer may reuse this memory as soon as the next tick starts.
        NSData *pcm=[NSData dataWithBytes:frame->wav length:(NSUInteger)frame->wavLength];
        AVAudioPlayer *player=[[AVAudioPlayer alloc] initWithData:pcm error:nil];
        if (player.duration>0) {
            [_voice stop];
            _voice=player;
            _decodedVoices++;
            player.volume=gain/100.f;
            if ([player play]) _triggered++;
        }
    }
    for (NSUInteger i=0;i<16;i++) if (bits & (1u<<i)) {
        AVAudioPlayer *p=_bank[@(i)];
        p.currentTime=0;
        if ([p play]) _triggered++;
    }
}
@end
