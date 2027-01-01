package dev.loveplus.content;

import android.content.ComponentName;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.ActivityInfo;
import android.content.pm.PackageManager;
import android.os.Build;
import android.os.Bundle;
import android.os.Looper;
import android.view.Display;
import android.view.Surface;
import android.view.SurfaceHolder;
import android.view.SurfaceView;
import android.view.View;
import android.view.ViewGroup;
import android.view.Window;
import android.view.WindowManager;
import com.unity3d.player.UnityPlayerActivity;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.TimeUnit;

public final class GraphicsActivity extends UnityPlayerActivity {
    private static final int BACKEND_COUNT = 3;
    private SharedPreferences prefs;
    private volatile int requestedFps = 60;
    private volatile float activeRefreshRateHz = 60f;
    private SurfaceView hookedSurfaceView;
    private static volatile boolean activityResumed = false;
    private static volatile boolean lplusForegroundActive = false;

    public static void setLplusForegroundActive(boolean active) {
        lplusForegroundActive = active;
    }

    public static boolean isLplusForegroundActive() {
        return activityResumed && lplusForegroundActive;
    }

    @Override protected void onCreate(Bundle savedInstanceState) {
        prefs = getSharedPreferences("graphics_backend", MODE_PRIVATE);
        int savedFps = prefs.getInt("target_fps", 60);
        if (savedFps > 0) requestedFps = savedFps;
        super.onCreate(savedInstanceState);
        applyJumpCutRotationAnimation();
        applyWindowRefreshRate(requestedFps);
    }

    @Override protected String updateUnityCommandLineArguments(String args) {
        prefs = getSharedPreferences("graphics_backend", MODE_PRIVATE);
        int choice = prefs.getInt("choice", 0);
        // A forced backend that failed before the first frames must not lock out the user.
        if (prefs.getBoolean("starting", false) || choice < 0 || choice >= BACKEND_COUNT) {
            int savedFps = prefs.getInt("target_fps", 60);
            prefs.edit().clear().putInt("target_fps", savedFps).commit();
            choice = 0;
        }
        String base = args == null ? "" : args.replaceAll(
            "(?i)(?<!\\S)-force-(?:vulkan|gles(?:20|30|31aep|31|32)?)(?!\\S)", "").trim();
        if (choice == 0 || !prefs.edit().putBoolean("starting", true).commit()) return base;
        return (base + (choice == 1 ? " -force-vulkan" : " -force-gles30")).trim();
    }

    @Override protected void onResume() {
        super.onResume();
        activityResumed = true;
        applyJumpCutRotationAnimation();
        applyWindowRefreshRate(requestedFps);
    }

    @Override protected void onPause() {
        activityResumed = false;
        super.onPause();
    }

    @Override public void onWindowFocusChanged(boolean hasFocus) {
        super.onWindowFocusChanged(hasFocus);
        if (hasFocus) {
            applyJumpCutRotationAnimation();
            applyWindowRefreshRate(requestedFps);
        }
    }

    public void prepareInstantOrientationSwitch() {
        runOrientationActionSync(() -> applyJumpCutRotationAnimation());
    }

    public void requestLandscapeOrientation(final boolean preferReverse) {
        runOrientationActionSync(() -> {
            applyJumpCutRotationAnimation();
            setRequestedOrientation(preferReverse
                ? ActivityInfo.SCREEN_ORIENTATION_REVERSE_LANDSCAPE
                : ActivityInfo.SCREEN_ORIENTATION_LANDSCAPE);
        });
    }

    public void requestUserLandscapeOrientation() {
        runOrientationActionSync(() -> {
            applyJumpCutRotationAnimation();
            setRequestedOrientation(ActivityInfo.SCREEN_ORIENTATION_USER_LANDSCAPE);
        });
    }

    public void requestPortraitOrientation() {
        runOrientationActionSync(() -> {
            applyJumpCutRotationAnimation();
            setRequestedOrientation(ActivityInfo.SCREEN_ORIENTATION_PORTRAIT);
        });
    }

    private void runOrientationActionSync(final Runnable action) {
        if (isFinishing() || isDestroyed() || action == null) return;
        if (Looper.myLooper() == Looper.getMainLooper()) {
            action.run();
            return;
        }
        final CountDownLatch latch = new CountDownLatch(1);
        runOnUiThread(() -> {
            try {
                if (!isFinishing() && !isDestroyed()) action.run();
            } finally {
                latch.countDown();
            }
        });
        try {
            latch.await(60L, TimeUnit.MILLISECONDS);
        } catch (InterruptedException ignored) {
            Thread.currentThread().interrupt();
        }
    }

    private void applyJumpCutRotationAnimation() {
        if (isFinishing() || isDestroyed()) return;
        Window window = getWindow();
        if (window == null) return;
        WindowManager.LayoutParams params = window.getAttributes();
        if (params != null && params.rotationAnimation != WindowManager.LayoutParams.ROTATION_ANIMATION_JUMPCUT) {
            params.rotationAnimation = WindowManager.LayoutParams.ROTATION_ANIMATION_JUMPCUT;
            window.setAttributes(params);
        }
    }

    public void applyTargetFrameRate(int targetFps) {
        if (targetFps <= 0) return;
        requestedFps = targetFps;
        if (prefs != null) prefs.edit().putInt("target_fps", targetFps).apply();
        runOnUiThread(() -> applyWindowRefreshRate(targetFps));
    }

    private void applyWindowRefreshRate(int targetFps) {
        if (isFinishing() || isDestroyed() || targetFps <= 0) return;
        Window window = getWindow();
        if (window == null) return;
        Display display = Build.VERSION.SDK_INT >= 30 ? getDisplay() : null;
        if (display == null) display = getWindowManager().getDefaultDisplay();
        if (display == null) return;
        Display.Mode current = display.getMode();
        Display.Mode[] supported = display.getSupportedModes();
        if (current == null || supported == null || supported.length == 0) return;

        int width = current.getPhysicalWidth();
        int height = current.getPhysicalHeight();
        boolean hasSameResolution = false;
        for (Display.Mode mode : supported) {
            if (mode.getPhysicalWidth() == width && mode.getPhysicalHeight() == height) {
                hasSameResolution = true;
                break;
            }
        }

        Display.Mode exact = null;
        float exactDiff = Float.MAX_VALUE;
        Display.Mode multiple = null;
        Display.Mode higher = null;
        Display.Mode highest = null;

        for (Display.Mode mode : supported) {
            if (hasSameResolution && (mode.getPhysicalWidth() != width || mode.getPhysicalHeight() != height)) {
                continue;
            }
            float hz = mode.getRefreshRate();
            if (highest == null || hz > highest.getRefreshRate()) {
                highest = mode;
            }
            float diff = Math.abs(hz - targetFps);
            if (diff <= 1.5f && diff < exactDiff) {
                exact = mode;
                exactDiff = diff;
            }
            if (hz >= targetFps - 1.5f) {
                int divisor = Math.max(1, Math.round(hz / targetFps));
                if (Math.abs(hz - divisor * targetFps) <= 1.5f) {
                    if (multiple == null || hz < multiple.getRefreshRate()) {
                        multiple = mode;
                    }
                }
                if (higher == null || hz < higher.getRefreshRate()) {
                    higher = mode;
                }
            }
        }

        Display.Mode chosen = exact != null ? exact
            : multiple != null ? multiple
            : higher != null ? higher
            : highest;
        if (chosen == null) return;

        WindowManager.LayoutParams params = window.getAttributes();
        boolean changedAttrs = false;
        if (params.rotationAnimation != WindowManager.LayoutParams.ROTATION_ANIMATION_JUMPCUT) {
            params.rotationAnimation = WindowManager.LayoutParams.ROTATION_ANIMATION_JUMPCUT;
            changedAttrs = true;
        }
        if (params.preferredDisplayModeId != chosen.getModeId() ||
            Math.abs(params.preferredRefreshRate - chosen.getRefreshRate()) > 0.01f) {
            params.preferredDisplayModeId = chosen.getModeId();
            params.preferredRefreshRate = chosen.getRefreshRate();
            changedAttrs = true;
        }
        if (changedAttrs) {
            window.setAttributes(params);
        }

        if (Build.VERSION.SDK_INT >= 30 && mUnityPlayer != null) {
            final float chosenHz = chosen.getRefreshRate();
            activeRefreshRateHz = chosenHz;
            SurfaceView surfaceView = findSurfaceView(mUnityPlayer);
            if (surfaceView != null) {
                if (hookedSurfaceView != surfaceView) {
                    hookedSurfaceView = surfaceView;
                    surfaceView.getHolder().addCallback(new SurfaceHolder.Callback() {
                        @Override public void surfaceCreated(SurfaceHolder holder) {
                            applySurfaceFrameRate(holder.getSurface(), activeRefreshRateHz);
                        }
                        @Override public void surfaceChanged(SurfaceHolder holder, int format, int w, int h) {
                            applySurfaceFrameRate(holder.getSurface(), activeRefreshRateHz);
                        }
                        @Override public void surfaceDestroyed(SurfaceHolder holder) {}
                    });
                }
                applySurfaceFrameRate(surfaceView.getHolder().getSurface(), chosenHz);
                surfaceView.postDelayed(() ->
                    applySurfaceFrameRate(surfaceView.getHolder().getSurface(), chosenHz), 250L);
            }
        }
    }

    private static SurfaceView findSurfaceView(View root) {
        if (root instanceof SurfaceView) return (SurfaceView) root;
        if (root instanceof ViewGroup) {
            ViewGroup group = (ViewGroup) root;
            for (int i = 0, n = group.getChildCount(); i < n; i++) {
                SurfaceView found = findSurfaceView(group.getChildAt(i));
                if (found != null) return found;
            }
        }
        return null;
    }

    private static void applySurfaceFrameRate(Surface surface, float frameRateHz) {
        if (Build.VERSION.SDK_INT >= 30 && surface != null && surface.isValid() && frameRateHz > 0f) {
            int compatibility = (Build.VERSION.SDK_INT >= 31 && frameRateHz >= 85f)
                ? Surface.FRAME_RATE_COMPATIBILITY_FIXED_SOURCE
                : Surface.FRAME_RATE_COMPATIBILITY_DEFAULT;
            surface.setFrameRate(frameRateHz, compatibility);
        }
    }

    public void graphicsReady() {
        if (prefs != null && prefs.getBoolean("starting", false)) prefs.edit().remove("starting").apply();
    }

    public int getGraphicsBackendChoice() {
        if (prefs == null) prefs = getSharedPreferences("graphics_backend", MODE_PRIVATE);
        int choice = prefs.getInt("choice", 0);
        return (choice >= 0 && choice < BACKEND_COUNT) ? choice : 0;
    }

    public boolean setGraphicsBackendChoice(int choice) {
        if (choice < 0 || choice >= BACKEND_COUNT) return false;
        if (prefs == null) prefs = getSharedPreferences("graphics_backend", MODE_PRIVATE);
        return prefs.edit().putInt("choice", choice).remove("starting").commit();
    }

    public boolean resetGraphicsBackend() {
        if (prefs == null) prefs = getSharedPreferences("graphics_backend", MODE_PRIVATE);
        if (prefs.getInt("choice", 0) == 0) return false;
        int savedFps = prefs.getInt("target_fps", 60);
        return prefs.edit().clear().putInt("target_fps", savedFps).commit();
    }

    public void restartApplication() {
        if (prefs == null) prefs = getSharedPreferences("graphics_backend", MODE_PRIVATE);
        if (prefs != null && prefs.getBoolean("starting", false)) {
            prefs.edit().remove("starting").commit();
        }
        final Runnable relaunch = () -> {
            PackageManager pm = getPackageManager();
            String pkg = getPackageName();
            Intent launchIntent = pm != null ? pm.getLaunchIntentForPackage(pkg) : null;
            ComponentName component = (launchIntent != null && launchIntent.getComponent() != null)
                ? launchIntent.getComponent()
                : getComponentName();
            Intent restartIntent = Intent.makeRestartActivityTask(component);
            restartIntent.setPackage(pkg);
            startActivity(restartIntent);
            Runtime.getRuntime().exit(0);
        };
        if (Looper.myLooper() == Looper.getMainLooper()) {
            relaunch.run();
            return;
        }
        final Throwable[] failure = new Throwable[1];
        final CountDownLatch latch = new CountDownLatch(1);
        runOnUiThread(() -> {
            try {
                relaunch.run();
            } catch (Throwable error) {
                failure[0] = error;
            } finally {
                latch.countDown();
            }
        });
        try {
            latch.await(2000L, TimeUnit.MILLISECONDS);
        } catch (InterruptedException ignored) {
            Thread.currentThread().interrupt();
        }
        if (failure[0] != null) {
            throw new RuntimeException("Failed to restart GraphicsActivity", failure[0]);
        }
    }
}
