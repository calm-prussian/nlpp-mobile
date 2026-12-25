#import <UIKit/UIKit.h>
#import <UniformTypeIdentifiers/UniformTypeIdentifiers.h>
#include <stdlib.h>

extern "C" void UnitySendMessage(const char *, const char *, const char *);
extern "C" UIViewController *UnityGetGLViewController(void);

@interface LovePlusContentPicker : NSObject <UIDocumentPickerDelegate, UIAdaptivePresentationControllerDelegate>
@property(nonatomic, strong) UIDocumentPickerViewController *controller;
@property(nonatomic, copy) NSString *receiver;
@property(nonatomic, copy) NSString *cache;
@property(atomic) BOOL cancelled;
@property(nonatomic) BOOL copying;
@property(nonatomic) BOOL saveArchive;
@property(nonatomic) BOOL patchArchive;
@property(nonatomic) BOOL modelBinary;
@property(nonatomic) BOOL exportArchive;
@end

static LovePlusContentPicker *picker;

static void sendUnityMessageOnMainThread(NSString *receiver, NSString *method, NSString *value)
{
    if (!receiver.length || !method.length) return;
    NSString *payload = value ?: @"";
    if (NSThread.isMainThread)
    {
        UnitySendMessage(receiver.UTF8String, method.UTF8String, payload.UTF8String);
    }
    else
    {
        NSString *receiverCopy = [receiver copy];
        NSString *methodCopy = [method copy];
        NSString *payloadCopy = [payload copy];
        dispatch_async(dispatch_get_main_queue(), ^{
            UnitySendMessage(receiverCopy.UTF8String, methodCopy.UTF8String, payloadCopy.UTF8String);
        });
    }
}

@implementation LovePlusContentPicker
- (void)send:(NSString *)method value:(NSString *)value
{
    // UnitySendMessage must run on Unity's main thread.
    sendUnityMessageOnMainThread(self.receiver, method, value);
}

- (void)finish:(NSString *)path error:(NSError *)error
{
    if (!self.controller && !self.copying) return;
    BOOL wasExport = self.exportArchive;
    self.copying = NO;
    self.exportArchive = NO;
    self.controller = nil;
    if (wasExport)
    {
        if (self.cancelled)
            [self send:@"OnSaveExported" value:@""];
        else if (error)
            [self send:@"OnSaveExportError" value:error.localizedDescription ?: @"导出存档失败。"];
        else
            [self send:@"OnSaveExported" value:path ?: @""];
        return;
    }
    if (self.cancelled)
        [self send:@"OnPackSelected" value:@""];
    else if (error)
        [self send:@"OnPackError" value:error.localizedDescription ?: @"读取所选文件失败。"];
    else
        [self send:@"OnPackSelected" value:path ?: @""];
}

- (void)documentPickerWasCancelled:(UIDocumentPickerViewController *)controller
{
    [self finish:nil error:nil];
}

- (void)presentationControllerDidDismiss:(UIPresentationController *)presentationController
{
    // Handles interactive sheet swipe-to-dismiss on iOS 13/14+ when the user closes
    // the modal picker without tapping the Cancel button.
    if (!self.copying)
        [self finish:nil error:nil];
}

- (void)documentPicker:(UIDocumentPickerViewController *)controller didPickDocumentsAtURLs:(NSArray<NSURL *> *)urls
{
    if (self.exportArchive)
    {
        [self finish:(urls.firstObject ? @"ok" : @"") error:nil];
        return;
    }

    NSURL *url = urls.firstObject;
    NSString *rawName = url ? url.lastPathComponent : @"";
    NSString *trimmedName = [rawName stringByTrimmingCharactersInSet:[NSCharacterSet whitespaceAndNewlineCharacterSet]];
    NSString *pickedExt = trimmedName.length > 0 ? trimmedName.pathExtension.lowercaseString : @"";
    BOOL validExt = self.modelBinary
        ? [pickedExt isEqualToString:@"bin"]
        : self.patchArchive
            ? ([pickedExt isEqualToString:@"zip"] || [pickedExt isEqualToString:@"lpk"] || [pickedExt isEqualToString:@"lpcontent"])
            : self.saveArchive
                ? [pickedExt isEqualToString:@"zip"]
                : ([pickedExt isEqualToString:@"lpk"] || [pickedExt isEqualToString:@"lpcontent"]);
    if (!url || !validExt)
    {
        NSString *shownName = trimmedName.length > 0 ? trimmedName : @"未知文件";
        NSString *message = self.modelBinary
            ? [NSString stringWithFormat:@"请选择 Whisper GGML .bin 语音模型文件（当前选择：%@）。", shownName]
            : self.patchArchive
                ? [NSString stringWithFormat:@"请选择覆盖 .zip 或补丁 .lpk 文件（当前选择：%@）。", shownName]
                : self.saveArchive
                    ? [NSString stringWithFormat:@"请选择存档 .zip 文件（当前选择：%@）。", shownName]
                    : [NSString stringWithFormat:@"请选择 .lpk 完整资源包（当前选择：%@）。", shownName];
        [self finish:nil error:[NSError errorWithDomain:@"LovePlus" code:1
            userInfo:@{NSLocalizedDescriptionKey: message}]];
        return;
    }

    NSString *extension = self.modelBinary
        ? @"bin"
        : self.patchArchive
            ? pickedExt
            : (self.saveArchive ? @"zip" : @"lpk");
    self.copying = YES;
    NSString *destFilename = nil;
    if (self.patchArchive && trimmedName.length > 0)
    {
        NSString *stem = [trimmedName stringByDeletingPathExtension];
        NSRegularExpression *regex = [NSRegularExpression regularExpressionWithPattern:@"[^A-Za-z0-9._\\-\\u4e00-\\u9fa5]"
            options:0 error:nil];
        NSString *safeStem = regex
            ? [regex stringByReplacingMatchesInString:stem options:0 range:NSMakeRange(0, stem.length) withTemplate:@"_"]
            : @"";
        if ([safeStem hasPrefix:@"."]) safeStem = [@"_" stringByAppendingString:safeStem];
        if (safeStem.length > 80) safeStem = [safeStem substringToIndex:80];
        if (safeStem.length > 0)
            destFilename = [NSString stringWithFormat:@"%@.%@", safeStem, extension];
    }
    if (!destFilename.length)
        destFilename = [NSString stringWithFormat:@"selected-%@.%@", NSUUID.UUID.UUIDString, extension];
    NSString *destination = [self.cache stringByAppendingPathComponent:destFilename];

    NSFileManager *files = NSFileManager.defaultManager;
    NSError *dirError = nil;
    if (![files createDirectoryAtPath:self.cache withIntermediateDirectories:YES attributes:nil error:&dirError])
    {
        [self finish:nil error:dirError];
        return;
    }
    if ([files fileExistsAtPath:destination])
        [files removeItemAtPath:destination error:nil];

    // Fast path for asCopy:YES / UIDocumentPickerModeImport: iOS stages a temporary
    // copy (APFS Copy-on-Write clone on local storage) in tmp/*-Inbox and deletes it
    // when this delegate returns. Moving it synchronously into our cache is an O(1)
    // metadata rename within the same container and avoids a second 5 GB flash write.
    NSURL *destinationURL = [NSURL fileURLWithPath:destination];
    NSError *moveError = nil;
    if ([files moveItemAtURL:url toURL:destinationURL error:&moveError])
    {
        if (self.saveArchive)
        {
            NSDictionary *attrs = [files attributesOfItemAtPath:destination error:nil];
            unsigned long long fileSize = [attrs[NSFileSize] unsignedLongLongValue];
            if (fileSize > 1024ULL * 1024ULL * 1024ULL)
            {
                [files removeItemAtPath:destination error:nil];
                [self finish:nil error:[NSError errorWithDomain:@"LovePlus" code:4
                    userInfo:@{NSLocalizedDescriptionKey: @"存档 ZIP 超过 1 GB，请检查所选文件。"}]];
                return;
            }
        }
        [self finish:destination error:nil];
        return;
    }

    // Fallback path: stream-copy via NSFileCoordinator if direct move across volumes failed.
    [self send:@"OnPackCopyProgress" value:@"0"];
    dispatch_async(dispatch_get_global_queue(QOS_CLASS_USER_INITIATED, 0), ^{
        @autoreleasepool
        {
            BOOL scoped = [url startAccessingSecurityScopedResource];
            __block NSError *failure = nil;
            NSError *coordinationError = nil;
            NSFileCoordinator *coordinator = [[NSFileCoordinator alloc] initWithFilePresenter:nil];
            [coordinator coordinateReadingItemAtURL:url options:0 error:&coordinationError
                byAccessor:^(NSURL *readURL) {
                    if (![files createDirectoryAtPath:self.cache withIntermediateDirectories:YES
                        attributes:nil error:&failure]) return;
                    NSInputStream *input = readURL ? [NSInputStream inputStreamWithURL:readURL] : nil;
                    NSOutputStream *output = [NSOutputStream outputStreamToFileAtPath:destination append:NO];
                    if (!input || !output)
                    {
                        failure = [NSError errorWithDomain:@"LovePlus" code:5
                            userInfo:@{NSLocalizedDescriptionKey: @"无法打开所选文件，请确认文件已下载到本机存储。"}];
                        return;
                    }
                    uint8_t *buffer = (uint8_t *)malloc(1024 * 1024);
                    if (!buffer)
                    {
                        failure = [NSError errorWithDomain:@"LovePlus" code:2
                            userInfo:@{NSLocalizedDescriptionKey: @"读取资源包时内存不足。"}];
                        return;
                    }
                    [input open];
                    [output open];
                    int64_t total = 0;
                    int64_t reported = 0;
                    while (!self.cancelled)
                    {
                        NSInteger count = [input read:buffer maxLength:1024 * 1024];
                        if (count == 0) break;
                        if (count < 0)
                        {
                            failure = input.streamError ?: [NSError errorWithDomain:@"LovePlus" code:5
                                userInfo:@{NSLocalizedDescriptionKey: @"读取所选文件中断，请确认文件已完整下载到本机。"}];
                            break;
                        }
                        if (self.saveArchive && total + count > 1024LL * 1024 * 1024)
                        {
                            failure = [NSError errorWithDomain:@"LovePlus" code:4
                                userInfo:@{NSLocalizedDescriptionKey: @"存档 ZIP 超过 1 GB，请检查所选文件。"}];
                            break;
                        }
                        NSInteger offset = 0;
                        while (offset < count && !self.cancelled)
                        {
                            NSInteger written = [output write:buffer + offset maxLength:count - offset];
                            if (written <= 0)
                            {
                                failure = output.streamError ?: [NSError errorWithDomain:@"LovePlus" code:3
                                    userInfo:@{NSLocalizedDescriptionKey: @"资源包写入失败，请检查剩余空间。"}];
                                break;
                            }
                            offset += written;
                        }
                        if (failure) break;
                        total += count;
                        if (total - reported >= 16 * 1024 * 1024)
                        {
                            reported = total;
                            NSString *value = [NSString stringWithFormat:@"%lld", total / (1024 * 1024)];
                            [self send:@"OnPackCopyProgress" value:value];
                        }
                    }
                    [input close];
                    [output close];
                    free(buffer);
                }];
            if (scoped) [url stopAccessingSecurityScopedResource];
            NSError *error = failure ?: coordinationError;
            dispatch_async(dispatch_get_main_queue(), ^{
                if (error || self.cancelled)
                    [NSFileManager.defaultManager removeItemAtPath:destination error:nil];
                [self finish:destination error:error];
            });
        }
    });
}
@end

static UIDocumentPickerViewController *createDocumentPicker(BOOL saveArchive, BOOL patchArchive, BOOL modelBinary)
{
    if (@available(iOS 14.0, *))
    {
        NSMutableArray<UTType *> *types = [NSMutableArray array];
        NSArray<UTType *> *baseTypes = @[
            UTTypeItem,
            UTTypeData,
            UTTypeContent,
            UTTypePackage,
            UTTypeArchive,
            UTTypeZIP
        ];
        for (UTType *type in baseTypes)
        {
            if (type && ![types containsObject:type])
                [types addObject:type];
        }
        // Explicitly query all system-registered UTTypes for our extensions without
        // supertype constraints, so third-party apps hijacking .lpk with non-data or
        // package UTIs can never grey out the resource pack.
        NSArray<NSString *> *extensions = modelBinary
            ? @[@"bin"]
            : patchArchive
                ? @[@"zip", @"lpk", @"lpcontent"]
                : (saveArchive ? @[@"zip"] : @[@"lpk", @"lpcontent"]);
        for (NSString *ext in extensions)
        {
            NSArray<UTType *> *matched = [UTType typesWithTag:ext
                tagClass:UTTagClassFilenameExtension conformingToType:nil];
            for (UTType *type in matched)
            {
                if (![types containsObject:type])
                    [types addObject:type];
            }
            UTType *primary = [UTType typeWithFilenameExtension:ext];
            if (primary && ![types containsObject:primary])
                [types addObject:primary];
        }
        // asCopy:YES lets iOS DocumentManager materialize/APFS-clone the file into
        // our sandbox inbox directly, avoiding iOS 14 open-in-place security-scoped
        // token handoff failures on sideloaded / TrollStore builds.
        return [[UIDocumentPickerViewController alloc] initForOpeningContentTypes:types asCopy:YES];
    }

    return [[UIDocumentPickerViewController alloc]
        initWithDocumentTypes:@[
            @"public.item",
            @"public.data",
            @"public.content",
            @"com.apple.package",
            @"public.archive",
            @"com.pkware.zip-archive",
            @"dev.yseternal.loveplus.lpk"
        ]
        inMode:UIDocumentPickerModeImport];
}

static UIViewController *findTopPresenter(void)
{
    UIViewController *presenter = UnityGetGLViewController();
    while (presenter.presentedViewController && !presenter.presentedViewController.isBeingDismissed)
        presenter = presenter.presentedViewController;
    return presenter;
}

static void presentPickerOnMainThread(NSString *receiver, NSString *cache, BOOL saveArchive, BOOL patchArchive, BOOL modelBinary)
{
    if (!picker) picker = [LovePlusContentPicker new];
    if (picker.controller || picker.copying) return;
    UIViewController *presenter = findTopPresenter();
    if (!presenter) return;

    picker.receiver = receiver;
    picker.cache = cache;
    picker.cancelled = NO;
    picker.saveArchive = saveArchive;
    picker.patchArchive = patchArchive;
    picker.modelBinary = modelBinary;
    picker.exportArchive = NO;

    UIDocumentPickerViewController *controller = createDocumentPicker(saveArchive, patchArchive, modelBinary);
    controller.delegate = picker;
    controller.allowsMultipleSelection = NO;
    if (controller.presentationController)
        controller.presentationController.delegate = picker;
    picker.controller = controller;

    [presenter presentViewController:controller animated:YES completion:^{
        if (controller.presentationController)
            controller.presentationController.delegate = picker;
    }];
}

static void presentExportPickerOnMainThread(NSString *receiver, NSString *filePath)
{
    if (!receiver.length) return;
    if (!filePath.length || ![NSFileManager.defaultManager fileExistsAtPath:filePath])
    {
        sendUnityMessageOnMainThread(receiver, @"OnSaveExportError", @"待导出的临时存档包不存在。");
        return;
    }
    if (!picker) picker = [LovePlusContentPicker new];
    if (picker.controller || picker.copying)
    {
        sendUnityMessageOnMainThread(receiver, @"OnSaveExportError", @"文件选择器正在使用中，请稍候。");
        return;
    }
    UIViewController *presenter = findTopPresenter();
    if (!presenter)
    {
        sendUnityMessageOnMainThread(receiver, @"OnSaveExportError", @"无法打开系统文件保存器。");
        return;
    }

    picker.receiver = receiver;
    picker.cache = nil;
    picker.cancelled = NO;
    picker.saveArchive = YES;
    picker.patchArchive = NO;
    picker.modelBinary = NO;
    picker.exportArchive = YES;

    NSURL *fileURL = [NSURL fileURLWithPath:filePath];
    UIDocumentPickerViewController *controller = nil;
    if (@available(iOS 14.0, *))
    {
        controller = [[UIDocumentPickerViewController alloc]
            initForExportingURLs:@[fileURL] asCopy:YES];
    }
    else
    {
        controller = [[UIDocumentPickerViewController alloc]
            initWithURL:fileURL inMode:UIDocumentPickerModeExportToService];
    }
    controller.delegate = picker;
    if (controller.presentationController)
        controller.presentationController.delegate = picker;
    picker.controller = controller;

    [presenter presentViewController:controller animated:YES completion:^{
        if (controller.presentationController)
            controller.presentationController.delegate = picker;
    }];
}

static void chooseFile(const char *receiver, const char *cache, BOOL saveArchive, BOOL patchArchive, BOOL modelBinary)
{
    NSString *receiverStr = receiver ? [NSString stringWithUTF8String:receiver] : @"";
    NSString *cacheStr = cache ? [NSString stringWithUTF8String:cache] : @"";
    if (NSThread.isMainThread)
    {
        presentPickerOnMainThread(receiverStr, cacheStr, saveArchive, patchArchive, modelBinary);
    }
    else
    {
        dispatch_async(dispatch_get_main_queue(), ^{
            presentPickerOnMainThread(receiverStr, cacheStr, saveArchive, patchArchive, modelBinary);
        });
    }
}

extern "C" void lp_content_choose(const char *receiver, const char *cache)
{
    chooseFile(receiver, cache, NO, NO, NO);
}

extern "C" void lp_save_choose(const char *receiver, const char *cache)
{
    chooseFile(receiver, cache, YES, NO, NO);
}

extern "C" void lp_patch_choose(const char *receiver, const char *cache)
{
    chooseFile(receiver, cache, NO, YES, NO);
}

extern "C" void lp_model_choose(const char *receiver, const char *cache)
{
    chooseFile(receiver, cache, NO, NO, YES);
}

extern "C" void lp_save_export(const char *receiver, const char *sourcePath)
{
    if (!receiver) return;
    NSString *receiverStr = [NSString stringWithUTF8String:receiver];
    NSString *pathStr = sourcePath ? [NSString stringWithUTF8String:sourcePath] : @"";
    if (NSThread.isMainThread)
    {
        presentExportPickerOnMainThread(receiverStr, pathStr);
    }
    else
    {
        dispatch_async(dispatch_get_main_queue(), ^{
            presentExportPickerOnMainThread(receiverStr, pathStr);
        });
    }
}

extern "C" void lp_content_cancel(void)
{
    if (!picker) return;
    picker.cancelled = YES;
    if (picker.controller && !picker.copying)
    {
        UIDocumentPickerViewController *active = picker.controller;
        [active dismissViewControllerAnimated:YES completion:^{
            [picker finish:nil error:nil];
        }];
    }
}

extern "C" int64_t lp_content_available_bytes(const char *path)
{
    if (!path) return -1;
    NSDictionary *attributes = [NSFileManager.defaultManager attributesOfFileSystemForPath:
        [NSString stringWithUTF8String:path] error:nil];
    NSNumber *available = attributes[NSFileSystemFreeSize];
    return available ? available.longLongValue : -1;
}
