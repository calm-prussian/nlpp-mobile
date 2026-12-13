#import <Foundation/Foundation.h>
#import <Photos/Photos.h>
#import <UIKit/UIKit.h>
#include <mutex>
#include <unordered_map>

namespace {
std::mutex g_photoStatusMutex;
std::unordered_map<int, int> g_photoStatusById;
int g_nextPhotoRequestId = 1;

void SetPhotoRequestStatus(int requestId, int status) {
    std::lock_guard<std::mutex> lock(g_photoStatusMutex);
    g_photoStatusById[requestId] = status;
}

bool HasPhotoLibraryUsageDescription() {
    NSBundle* bundle = [NSBundle mainBundle];
    return [bundle objectForInfoDictionaryKey:@"NSPhotoLibraryAddUsageDescription"] != nil ||
           [bundle objectForInfoDictionaryKey:@"NSPhotoLibraryUsageDescription"] != nil;
}

void PerformAssetFileSave(NSURL* fileUrl, int requestId) {
    [[PHPhotoLibrary sharedPhotoLibrary] performChanges:^{
        PHAssetCreationRequest* request = [PHAssetCreationRequest creationRequestForAsset];
        [request addResourceWithType:PHAssetResourceTypePhoto fileURL:fileUrl options:nil];
    } completionHandler:^(BOOL success, NSError* _Nullable error) {
        if (!success && error != nil) {
            NSLog(@"[LovePlusPhotoGallery] Failed to export photo: %@", error);
        }
        SetPhotoRequestStatus(requestId, success ? 1 : -2);
    }];
}

void RequestAuthorizationAndSave(NSURL* fileUrl, int requestId) {
    if (@available(iOS 14, *)) {
        PHAuthorizationStatus current = [PHPhotoLibrary authorizationStatusForAccessLevel:PHAccessLevelAddOnly];
        if (current == PHAuthorizationStatusAuthorized || current == PHAuthorizationStatusLimited) {
            PerformAssetFileSave(fileUrl, requestId);
            return;
        }
        if (current == PHAuthorizationStatusDenied || current == PHAuthorizationStatusRestricted) {
            SetPhotoRequestStatus(requestId, -1);
            return;
        }
        [PHPhotoLibrary requestAuthorizationForAccessLevel:PHAccessLevelAddOnly handler:^(PHAuthorizationStatus status) {
            if (status == PHAuthorizationStatusAuthorized || status == PHAuthorizationStatusLimited) {
                PerformAssetFileSave(fileUrl, requestId);
            } else {
                SetPhotoRequestStatus(requestId, -1);
            }
        }];
    } else {
        PHAuthorizationStatus current = [PHPhotoLibrary authorizationStatus];
        if (current == PHAuthorizationStatusAuthorized) {
            PerformAssetFileSave(fileUrl, requestId);
            return;
        }
        if (current == PHAuthorizationStatusDenied || current == PHAuthorizationStatusRestricted) {
            SetPhotoRequestStatus(requestId, -1);
            return;
        }
        [PHPhotoLibrary requestAuthorization:^(PHAuthorizationStatus status) {
            if (status == PHAuthorizationStatusAuthorized) {
                PerformAssetFileSave(fileUrl, requestId);
            } else {
                SetPhotoRequestStatus(requestId, -1);
            }
        }];
    }
}
} // namespace

extern "C" {
// Returns >0 requestId while pending (0 = pending, 1 = saved, -1 = permission denied, -2 = save failed).
int LovePlusBeginSaveImageToIosPhotos(const char* imagePath) {
    if (imagePath == nullptr || imagePath[0] == '\0') {
        return 0;
    }
    @autoreleasepool {
        if (!HasPhotoLibraryUsageDescription()) {
            NSLog(@"[LovePlusPhotoGallery] Missing NSPhotoLibraryAddUsageDescription in Info.plist; aborting photo export safely.");
            return 0;
        }
        NSString* path = [NSString stringWithUTF8String:imagePath];
        if (path == nil || ![[NSFileManager defaultManager] fileExistsAtPath:path]) {
            return 0;
        }
        NSURL* fileUrl = [NSURL fileURLWithPath:path];
        if (fileUrl == nil) {
            return 0;
        }
        int requestId = 0;
        {
            std::lock_guard<std::mutex> lock(g_photoStatusMutex);
            requestId = g_nextPhotoRequestId++;
            if (g_nextPhotoRequestId <= 0) {
                g_nextPhotoRequestId = 1;
            }
            g_photoStatusById[requestId] = 0;
        }
        RequestAuthorizationAndSave(fileUrl, requestId);
        return requestId;
    }
}

int LovePlusPollIosPhotoSaveStatus(int requestId) {
    std::lock_guard<std::mutex> lock(g_photoStatusMutex);
    auto it = g_photoStatusById.find(requestId);
    if (it == g_photoStatusById.end()) {
        return -2;
    }
    int status = it->second;
    if (status != 0) {
        g_photoStatusById.erase(it);
    }
    return status;
}

int LovePlusSaveImageToIosPhotos(const char* imagePath) {
    return LovePlusBeginSaveImageToIosPhotos(imagePath) > 0 ? 1 : 0;
}
}
