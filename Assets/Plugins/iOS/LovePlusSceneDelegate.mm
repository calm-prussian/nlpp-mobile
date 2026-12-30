#import <UIKit/UIKit.h>
#import "UnityAppController.h"

@interface UnityAppController (LovePlusSceneBridgePrivate)
- (UIWindowScene *)pickStartupWindowScene:(NSSet<UIScene *> *)scenes API_AVAILABLE(ios(13.0));
@end

__attribute__((visibility("default")))
@interface LovePlusSceneDelegate : UIResponder <UIWindowSceneDelegate>
@property (strong, nonatomic) UIWindow *window;
@end

__attribute__((visibility("default")))
@interface LovePlusUnityAppController : UnityAppController
@property (nonatomic, weak) UIWindowScene *loveplusStartupWindowScene API_AVAILABLE(ios(13.0));
- (void)loveplusConnectWindowScene:(UIWindowScene *)windowScene
                 connectionOptions:(UISceneConnectionOptions *)connectionOptions API_AVAILABLE(ios(13.0));
@end

@interface LovePlusUnityAppController ()
@property (nonatomic, copy) NSDictionary *loveplusDeferredLaunchOptions;
@property (nonatomic, assign) BOOL loveplusLaunchedFromScene;
@end

@implementation LovePlusUnityAppController

- (BOOL)loveplusHasSceneManifest
{
    id manifest = [[NSBundle mainBundle] objectForInfoDictionaryKey:@"UIApplicationSceneManifest"];
    return [manifest isKindOfClass:[NSDictionary class]];
}

- (BOOL)application:(UIApplication *)application didFinishLaunchingWithOptions:(NSDictionary *)launchOptions
{
    if (@available(iOS 13.0, *))
    {
        if ([self loveplusHasSceneManifest] && application.connectedScenes.count == 0)
        {
            self.loveplusDeferredLaunchOptions = launchOptions;
            if ([UIDevice currentDevice].generatesDeviceOrientationNotifications == NO)
                [[UIDevice currentDevice] beginGeneratingDeviceOrientationNotifications];
            return YES;
        }
    }

    self.loveplusLaunchedFromScene = YES;
    return [super application:application didFinishLaunchingWithOptions:launchOptions];
}

- (UISceneConfiguration *)application:(UIApplication *)application
configurationForConnectingSceneSession:(UISceneSession *)connectingSceneSession
                               options:(UISceneConnectionOptions *)options API_AVAILABLE(ios(13.0))
{
    UISceneConfiguration *config = [[UISceneConfiguration alloc] initWithName:@"Default Configuration"
                                                                 sessionRole:connectingSceneSession.role];
    config.delegateClass = [LovePlusSceneDelegate class];
    return config;
}

- (UIWindowScene *)pickStartupWindowScene:(NSSet<UIScene *> *)scenes API_AVAILABLE(ios(13.0))
{
    UIWindowScene *candidate = self.loveplusStartupWindowScene;
    if (candidate != nil)
        return candidate;
    return [super pickStartupWindowScene:scenes];
}

- (void)loveplusConnectWindowScene:(UIWindowScene *)windowScene
                 connectionOptions:(UISceneConnectionOptions *)connectionOptions API_AVAILABLE(ios(13.0))
{
    self.loveplusStartupWindowScene = windowScene;
    if (!self.loveplusLaunchedFromScene)
    {
        self.loveplusLaunchedFromScene = YES;
        NSDictionary *launchOptions = self.loveplusDeferredLaunchOptions;
        self.loveplusDeferredLaunchOptions = nil;
        [super application:UIApplication.sharedApplication didFinishLaunchingWithOptions:launchOptions];
    }

    if (self.window != nil)
    {
        if (self.window.windowScene != windowScene)
            self.window.windowScene = windowScene;
        [self.window makeKeyAndVisible];
    }
}

@end

@implementation LovePlusSceneDelegate

- (void)scene:(UIScene *)scene
willConnectToSession:(UISceneSession *)session
      options:(UISceneConnectionOptions *)connectionOptions API_AVAILABLE(ios(13.0))
{
    if (![scene isKindOfClass:[UIWindowScene class]])
        return;

    UIWindowScene *windowScene = (UIWindowScene *)scene;
    UnityAppController *appController = GetAppController();
    if ([appController isKindOfClass:[LovePlusUnityAppController class]])
    {
        [(LovePlusUnityAppController *)appController loveplusConnectWindowScene:windowScene
                                                              connectionOptions:connectionOptions];
    }

    if (appController.window != nil)
    {
        self.window = appController.window;
        if (self.window.windowScene != windowScene)
            self.window.windowScene = windowScene;
        [self.window makeKeyAndVisible];
    }

    if (connectionOptions.URLContexts.count > 0)
        [self scene:scene openURLContexts:connectionOptions.URLContexts];

    for (NSUserActivity *activity in connectionOptions.userActivities)
        [self scene:scene continueUserActivity:activity];
}

- (void)sceneWillEnterForeground:(UIScene *)scene API_AVAILABLE(ios(13.0))
{
    [GetAppController() applicationWillEnterForeground:UIApplication.sharedApplication];
}

- (void)sceneDidBecomeActive:(UIScene *)scene API_AVAILABLE(ios(13.0))
{
    UnityAppController *appController = GetAppController();
    if ([scene isKindOfClass:[UIWindowScene class]] &&
        [appController isKindOfClass:[LovePlusUnityAppController class]])
    {
        ((LovePlusUnityAppController *)appController).loveplusStartupWindowScene = (UIWindowScene *)scene;
    }

    [appController applicationDidBecomeActive:UIApplication.sharedApplication];

    if (appController.window != nil)
    {
        self.window = appController.window;
        if ([scene isKindOfClass:[UIWindowScene class]] &&
            self.window.windowScene != (UIWindowScene *)scene)
        {
            self.window.windowScene = (UIWindowScene *)scene;
        }
    }
}

- (void)sceneWillResignActive:(UIScene *)scene API_AVAILABLE(ios(13.0))
{
    [GetAppController() applicationWillResignActive:UIApplication.sharedApplication];
}

- (void)sceneDidEnterBackground:(UIScene *)scene API_AVAILABLE(ios(13.0))
{
    [GetAppController() applicationDidEnterBackground:UIApplication.sharedApplication];
}

- (void)scene:(UIScene *)scene openURLContexts:(NSSet<UIOpenURLContext *> *)URLContexts API_AVAILABLE(ios(13.0))
{
    UnityAppController *appController = GetAppController();
    UIApplication *app = UIApplication.sharedApplication;
    for (UIOpenURLContext *context in URLContexts)
    {
        if (context.URL == nil)
            continue;
        NSMutableDictionary<UIApplicationOpenURLOptionsKey, id> *options = [NSMutableDictionary dictionary];
        if (context.options.sourceApplication != nil)
            options[UIApplicationOpenURLOptionsSourceApplicationKey] = context.options.sourceApplication;
        if (context.options.annotation != nil)
            options[UIApplicationOpenURLOptionsAnnotationKey] = context.options.annotation;
        options[UIApplicationOpenURLOptionsOpenInPlaceKey] = @(context.options.openInPlace);
        [appController application:app openURL:context.URL options:options];
    }
}

- (void)scene:(UIScene *)scene continueUserActivity:(NSUserActivity *)userActivity API_AVAILABLE(ios(13.0))
{
    if (userActivity == nil)
        return;
    [GetAppController() application:UIApplication.sharedApplication
               continueUserActivity:userActivity
                 restorationHandler:^(__unused NSArray<id<UIUserActivityRestoring>> *restorableObjects) {}];
}

@end

IMPL_APP_CONTROLLER_SUBCLASS(LovePlusUnityAppController)
