package dev.loveplus.content;

import android.app.Activity;
import android.content.Context;
import android.content.pm.PackageManager;
import android.hardware.camera2.CameraAccessException;
import android.hardware.camera2.CameraCharacteristics;
import android.hardware.camera2.CameraManager;
import com.unity3d.player.UnityPlayer;

/**
 * Hardware camera flash/torch control for Experimental VR Photography.
 * Uses only documented Android Camera2 CameraManager APIs.
 */
public final class VrCameraHardware {
    private VrCameraHardware() {}

    private static String findBackFlashCameraId(CameraManager manager) {
        try {
            String fallbackWithFlash = null;
            for (String id : manager.getCameraIdList()) {
                CameraCharacteristics chars = manager.getCameraCharacteristics(id);
                Boolean hasFlash = chars.get(CameraCharacteristics.FLASH_INFO_AVAILABLE);
                if (hasFlash == null || !hasFlash) continue;
                Integer facing = chars.get(CameraCharacteristics.LENS_FACING);
                if (facing != null && facing == CameraCharacteristics.LENS_FACING_BACK) {
                    return id;
                }
                if (fallbackWithFlash == null) fallbackWithFlash = id;
            }
            return fallbackWithFlash;
        } catch (Exception ignored) {
            return null;
        }
    }

    public static boolean hasRearFlash() {
        Activity activity = UnityPlayer.currentActivity;
        if (activity == null) return false;
        try {
            if (!activity.getPackageManager().hasSystemFeature(PackageManager.FEATURE_CAMERA_FLASH))
                return false;
            CameraManager manager = (CameraManager) activity.getSystemService(Context.CAMERA_SERVICE);
            return manager != null && findBackFlashCameraId(manager) != null;
        } catch (Exception ignored) {
            return false;
        }
    }

    /**
     * Toggles the rear camera torch LED.
     * Returns "ok", "in_use", "unavailable", or an error string.
     */
    public static String setTorchEnabled(boolean enabled) {
        Activity activity = UnityPlayer.currentActivity;
        if (activity == null) return "unavailable";
        try {
            CameraManager manager = (CameraManager) activity.getSystemService(Context.CAMERA_SERVICE);
            if (manager == null) return "unavailable";
            String cameraId = findBackFlashCameraId(manager);
            if (cameraId == null) return "unavailable";
            manager.setTorchMode(cameraId, enabled);
            return "ok";
        } catch (CameraAccessException ex) {
            if (ex.getReason() == CameraAccessException.CAMERA_IN_USE ||
                ex.getReason() == CameraAccessException.MAX_CAMERAS_IN_USE) {
                return "in_use";
            }
            return "error:" + ex.getReason();
        } catch (Exception ex) {
            return "error:" + (ex.getMessage() != null ? ex.getMessage() : ex.getClass().getSimpleName());
        }
    }
}
