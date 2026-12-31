#import <AVFoundation/AVFoundation.h>
#import <Foundation/Foundation.h>
#import <UIKit/UIKit.h>

extern "C" {

int LovePlusVrCameraHasTorch() {
    AVCaptureDevice* device = [AVCaptureDevice defaultDeviceWithMediaType:AVMediaTypeVideo];
    return (device != nil && [device hasTorch] && [device isTorchAvailable]) ? 1 : 0;
}

int LovePlusVrCameraSetTorch(int enabled) {
    AVCaptureDevice* device = [AVCaptureDevice defaultDeviceWithMediaType:AVMediaTypeVideo];
    if (device == nil || ![device hasTorch] || ![device isTorchAvailable]) {
        return 0;
    }
    NSError* error = nil;
    if (![device lockForConfiguration:&error]) {
        return -1;
    }
    @try {
        AVCaptureTorchMode target = enabled != 0 ? AVCaptureTorchModeOn : AVCaptureTorchModeOff;
        if ([device isTorchModeSupported:target]) {
            [device setTorchMode:target];
            return 1;
        }
        return 0;
    } @finally {
        [device unlockForConfiguration];
    }
}

int LovePlusOpenIosPhotosApp() {
    NSURL* url = [NSURL URLWithString:@"photos-redirect://"];
    if (url == nil) return 0;
    dispatch_async(dispatch_get_main_queue(), ^{
        [[UIApplication sharedApplication] openURL:url options:@{} completionHandler:nil];
    });
    return 1;
}

}
