#import <UIKit/UIKit.h>
#include <stdlib.h>

extern "C" void UnitySendMessage(const char *, const char *, const char *);
extern "C" UIViewController *UnityGetGLViewController(void);

@interface LovePlusContentPicker : NSObject <UIDocumentPickerDelegate>
@property(nonatomic, strong) UIDocumentPickerViewController *controller;
@property(nonatomic, copy) NSString *receiver;
@property(nonatomic, copy) NSString *cache;
@property(atomic) BOOL cancelled;
@property(nonatomic) BOOL copying;
@property(nonatomic) BOOL saveArchive;
@end

static LovePlusContentPicker *picker;

@implementation LovePlusContentPicker
- (void)send:(NSString *)method value:(NSString *)value
{
    // UnitySendMessage must run on Unity's main thread.
    UnitySendMessage(self.receiver.UTF8String, method.UTF8String, value.UTF8String);
}

- (void)finish:(NSString *)path error:(NSError *)error
{
    self.copying = NO;
    self.controller = nil;
    if (self.cancelled)
        [self send:@"OnPackSelected" value:@""];
    else if (error)
        [self send:@"OnPackError" value:error.localizedDescription];
    else
        [self send:@"OnPackSelected" value:path ?: @""];
}

- (void)documentPickerWasCancelled:(UIDocumentPickerViewController *)controller
{
    [self finish:nil error:nil];
}

- (void)documentPicker:(UIDocumentPickerViewController *)controller didPickDocumentsAtURLs:(NSArray<NSURL *> *)urls
{
    NSURL *url = urls.firstObject;
    NSString *pickedExt = url ? url.pathExtension.lowercaseString : @"";
    BOOL validExt = self.saveArchive
        ? [pickedExt isEqualToString:@"zip"]
        : ([pickedExt isEqualToString:@"lpk"] || [pickedExt isEqualToString:@"lpcontent"]);
    if (!url || !validExt)
    {
        [self finish:nil error:[NSError errorWithDomain:@"LovePlus" code:1
            userInfo:@{NSLocalizedDescriptionKey: self.saveArchive ? @"请选择 3DS 存档 ZIP。" : @"请选择 .lpk 完整资源包。"}]];
        return;
    }
    NSString *extension = self.saveArchive ? @"zip" : @"lpk";
    self.copying = YES;
    NSString *destination = [self.cache stringByAppendingPathComponent:
        [NSString stringWithFormat:@"selected-%@.%@", NSUUID.UUID.UUIDString, extension]];
    dispatch_async(dispatch_get_global_queue(QOS_CLASS_USER_INITIATED, 0), ^{
        @autoreleasepool
        {
            BOOL scoped = [url startAccessingSecurityScopedResource];
            __block NSError *failure = nil;
            NSError *coordinationError = nil;
            NSFileCoordinator *coordinator = [[NSFileCoordinator alloc] initWithFilePresenter:nil];
            [coordinator coordinateReadingItemAtURL:url options:0 error:&coordinationError
                byAccessor:^(NSURL *readURL) {
                    NSFileManager *files = NSFileManager.defaultManager;
                    if (![files createDirectoryAtPath:self.cache withIntermediateDirectories:YES
                        attributes:nil error:&failure]) return;
                    NSInputStream *input = [NSInputStream inputStreamWithURL:readURL];
                    NSOutputStream *output = [NSOutputStream outputStreamToFileAtPath:destination append:NO];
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
                        if (count < 0) { failure = input.streamError; break; }
                        if (self.saveArchive && total + count > 1024LL * 1024 * 1024)
                        {
                            failure = [NSError errorWithDomain:@"LovePlus" code:4
                                userInfo:@{NSLocalizedDescriptionKey: @"存档 ZIP 超过 1 GB，请仅打包该游戏的主档和 ExtData。"}];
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
                            dispatch_async(dispatch_get_main_queue(), ^{
                                [self send:@"OnPackCopyProgress" value:value];
                            });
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

static void chooseFile(const char *receiver, const char *cache, BOOL saveArchive)
{
    if (!picker) picker = [LovePlusContentPicker new];
    if (picker.controller || picker.copying) return;
    picker.receiver = [NSString stringWithUTF8String:receiver];
    picker.cache = [NSString stringWithUTF8String:cache];
    picker.cancelled = NO;
    picker.saveArchive = saveArchive;
    // Open in place, then coordinate a bounded copy into our own cache. This
    // supports Files providers without reading a multi-GB archive into memory.
    picker.controller = [[UIDocumentPickerViewController alloc]
        initWithDocumentTypes:@[@"public.data"] inMode:UIDocumentPickerModeOpen];
    picker.controller.delegate = picker;
    picker.controller.allowsMultipleSelection = NO;
    [UnityGetGLViewController() presentViewController:picker.controller animated:YES completion:nil];
}

extern "C" void lp_content_choose(const char *receiver, const char *cache)
{
    chooseFile(receiver, cache, NO);
}

extern "C" void lp_save_choose(const char *receiver, const char *cache)
{
    chooseFile(receiver, cache, YES);
}

extern "C" void lp_content_cancel(void)
{
    picker.cancelled = YES;
    if (picker.controller && !picker.copying)
    {
        [picker.controller dismissViewControllerAnimated:YES completion:^{
            [picker finish:nil error:nil];
        }];
    }
}

extern "C" int64_t lp_content_available_bytes(const char *path)
{
    NSDictionary *attributes = [NSFileManager.defaultManager attributesOfFileSystemForPath:
        [NSString stringWithUTF8String:path] error:nil];
    NSNumber *available = attributes[NSFileSystemFreeSize];
    return available ? available.longLongValue : -1;
}
