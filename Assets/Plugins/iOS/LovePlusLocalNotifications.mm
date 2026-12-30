#import <Foundation/Foundation.h>
#import <UserNotifications/UserNotifications.h>

namespace {
void EnqueueIosNotification(UNUserNotificationCenter* center,
                            NSString* identifier,
                            double delaySeconds,
                            NSString* title,
                            NSString* body) {
    UNMutableNotificationContent* content = [[UNMutableNotificationContent alloc] init];
    content.title = title ?: @"LovePlus";
    content.body = body ?: @"";
    content.sound = [UNNotificationSound defaultSound];

    NSTimeInterval interval = delaySeconds >= 1.0 ? delaySeconds : 1.0;
    UNTimeIntervalNotificationTrigger* trigger =
        [UNTimeIntervalNotificationTrigger triggerWithTimeInterval:interval repeats:NO];

    [center removePendingNotificationRequestsWithIdentifiers:@[identifier]];
    UNNotificationRequest* request =
        [UNNotificationRequest requestWithIdentifier:identifier content:content trigger:trigger];
    [center addNotificationRequest:request withCompletionHandler:^(NSError* _Nullable error) {
        if (error != nil) {
            NSLog(@"[LovePlusLocalNotifications] Failed to schedule %@: %@", identifier, error);
        }
    }];
}
} // namespace

extern "C" {
void LovePlusRequestIosNotificationAuthorization() {
    if (@available(iOS 10.0, *)) {
        @autoreleasepool {
            UNUserNotificationCenter* center = [UNUserNotificationCenter currentNotificationCenter];
            UNAuthorizationOptions options = UNAuthorizationOptionAlert | UNAuthorizationOptionSound;
            [center requestAuthorizationWithOptions:options
                                  completionHandler:^(BOOL granted, NSError* _Nullable error) {
                if (error != nil) {
                    NSLog(@"[LovePlusLocalNotifications] Authorization error: %@", error);
                }
            }];
        }
    }
}

void LovePlusScheduleIosLocalNotification(const char* identifier,
                                          double delaySeconds,
                                          const char* title,
                                          const char* body) {
    if (identifier == nullptr || identifier[0] == '\0') {
        return;
    }
    if (@available(iOS 10.0, *)) {
        @autoreleasepool {
            NSString* idStr = [NSString stringWithUTF8String:identifier];
            NSString* titleStr = title != nullptr ? [NSString stringWithUTF8String:title] : @"LovePlus";
            NSString* bodyStr = body != nullptr ? [NSString stringWithUTF8String:body] : @"";
            if (idStr == nil) {
                return;
            }
            UNUserNotificationCenter* center = [UNUserNotificationCenter currentNotificationCenter];
            [center getNotificationSettingsWithCompletionHandler:^(UNNotificationSettings* _Nonnull settings) {
                if (settings.authorizationStatus == UNAuthorizationStatusNotDetermined) {
                    UNAuthorizationOptions options = UNAuthorizationOptionAlert | UNAuthorizationOptionSound;
                    [center requestAuthorizationWithOptions:options
                                          completionHandler:^(BOOL granted, NSError* _Nullable error) {
                        if (granted) {
                            EnqueueIosNotification(center, idStr, delaySeconds, titleStr, bodyStr);
                        }
                    }];
                } else if (settings.authorizationStatus == UNAuthorizationStatusAuthorized ||
                           settings.authorizationStatus == UNAuthorizationStatusProvisional) {
                    EnqueueIosNotification(center, idStr, delaySeconds, titleStr, bodyStr);
                }
            }];
        }
    }
}

void LovePlusCancelIosLocalNotification(const char* identifier) {
    if (identifier == nullptr || identifier[0] == '\0') {
        return;
    }
    if (@available(iOS 10.0, *)) {
        @autoreleasepool {
            NSString* idStr = [NSString stringWithUTF8String:identifier];
            if (idStr == nil) {
                return;
            }
            UNUserNotificationCenter* center = [UNUserNotificationCenter currentNotificationCenter];
            [center removePendingNotificationRequestsWithIdentifiers:@[idStr]];
            [center removeDeliveredNotificationsWithIdentifiers:@[idStr]];
        }
    }
}
}
