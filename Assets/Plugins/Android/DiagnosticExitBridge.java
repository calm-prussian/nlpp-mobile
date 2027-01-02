package dev.loveplus.content;

import android.app.Activity;
import android.app.ActivityManager;
import android.app.ApplicationExitInfo;
import android.content.Context;
import android.os.Build;
import com.unity3d.player.UnityPlayer;
import java.io.BufferedReader;
import java.io.InputStream;
import java.io.InputStreamReader;
import java.nio.charset.StandardCharsets;
import java.text.SimpleDateFormat;
import java.util.Date;
import java.util.List;
import java.util.Locale;

/**
 * Queries Android 11+ (API 30+) ApplicationExitInfo records so the next launch can
 * capture native crashes (SIGSEGV/SIGABRT), ANRs, OOM kills, and trace headers
 * without requiring extra permissions or invasive signal handlers.
 */
public final class DiagnosticExitBridge {
    private DiagnosticExitBridge() {}

    public static int getLatestExitReasonCode() {
        if (Build.VERSION.SDK_INT < 30) return -1;
        try {
            ApplicationExitInfo latest = queryLatestInfo();
            return latest != null ? latest.getReason() : -1;
        } catch (Throwable ignored) {
            return -1;
        }
    }

    public static long getLatestExitTimestampMillis() {
        if (Build.VERSION.SDK_INT < 30) return 0L;
        try {
            ApplicationExitInfo latest = queryLatestInfo();
            return latest != null ? latest.getTimestamp() : 0L;
        } catch (Throwable ignored) {
            return 0L;
        }
    }

    public static String describeRecentProcessExits(int maxEntries) {
        if (Build.VERSION.SDK_INT < 30) return "";
        try {
            Activity activity = UnityPlayer.currentActivity;
            if (activity == null) return "";
            ActivityManager am = (ActivityManager) activity.getSystemService(Context.ACTIVITY_SERVICE);
            if (am == null) return "";
            int limit = Math.max(1, Math.min(maxEntries, 6));
            List<ApplicationExitInfo> list = am.getHistoricalProcessExitReasons(activity.getPackageName(), 0, limit);
            if (list == null || list.isEmpty()) return "";

            StringBuilder sb = new StringBuilder(1024);
            SimpleDateFormat fmt = new SimpleDateFormat("yyyy-MM-dd HH:mm:ss", Locale.US);
            for (int i = 0; i < list.size(); i++) {
                ApplicationExitInfo info = list.get(i);
                if (info == null) continue;
                if (sb.length() > 0) sb.append('\n');
                int reason = info.getReason();
                long pssMb = info.getPss() / 1024L;
                long rssMb = info.getRss() / 1024L;
                String desc = info.getDescription();
                if (desc != null) {
                    desc = desc.replace('\n', ' ').replace('\r', ' ').trim();
                    if (desc.length() > 160) desc = desc.substring(0, 160) + "...";
                }
                sb.append("  #").append(i + 1).append(" [")
                  .append(fmt.format(new Date(info.getTimestamp()))).append("] ")
                  .append("reason=").append(reasonName(reason)).append('(').append(reason).append(')')
                  .append(" status=").append(info.getStatus())
                  .append(" importance=").append(info.getImportance())
                  .append(" pss=").append(pssMb).append("MB")
                  .append(" rss=").append(rssMb).append("MB");
                if (desc != null && !desc.isEmpty()) {
                    sb.append(" desc=\"").append(desc).append('"');
                }
                if (i == 0 && (reason == ApplicationExitInfo.REASON_CRASH_NATIVE
                        || reason == ApplicationExitInfo.REASON_ANR
                        || reason == ApplicationExitInfo.REASON_CRASH)) {
                    appendTracePreview(sb, info);
                }
            }
            return sb.toString();
        } catch (Throwable ignored) {
            return "";
        }
    }

    private static ApplicationExitInfo queryLatestInfo() {
        if (Build.VERSION.SDK_INT < 30) return null;
        Activity activity = UnityPlayer.currentActivity;
        if (activity == null) return null;
        ActivityManager am = (ActivityManager) activity.getSystemService(Context.ACTIVITY_SERVICE);
        if (am == null) return null;
        List<ApplicationExitInfo> list = am.getHistoricalProcessExitReasons(activity.getPackageName(), 0, 1);
        return (list != null && !list.isEmpty()) ? list.get(0) : null;
    }

    private static void appendTracePreview(StringBuilder sb, ApplicationExitInfo info) {
        if (Build.VERSION.SDK_INT < 30) return;
        try (InputStream raw = info.getTraceInputStream()) {
            if (raw == null) return;
            BufferedReader reader = new BufferedReader(new InputStreamReader(raw, StandardCharsets.UTF_8));
            int lines = 0;
            int chars = 0;
            String line;
            while ((line = reader.readLine()) != null && lines < 24 && chars < 2400) {
                String trimmed = line.trim();
                if (trimmed.isEmpty()) continue;
                sb.append("\n    | ").append(trimmed);
                lines++;
                chars += trimmed.length();
            }
        } catch (Throwable ignored) {
            // Note: native tombstones on some OEM ROMs may return binary protobuf or deny trace stream; safe to skip.
        }
    }

    private static String reasonName(int reason) {
        switch (reason) {
            case 1: return "EXIT_SELF";
            case 2: return "SIGNALED";
            case 3: return "LOW_MEMORY";
            case 4: return "CRASH";
            case 5: return "CRASH_NATIVE";
            case 6: return "ANR";
            case 7: return "INIT_FAILURE";
            case 8: return "PERMISSION_CHANGE";
            case 9: return "EXCESSIVE_RESOURCE";
            case 10: return "USER_REQUESTED";
            case 11: return "USER_STOPPED";
            case 12: return "DEPENDENCY_DIED";
            case 13: return "OTHER";
            case 14: return "FREEZER";
            case 15: return "PACKAGE_STATE_CHANGE";
            case 16: return "PACKAGE_UPDATED";
            default: return "UNKNOWN";
        }
    }
}
