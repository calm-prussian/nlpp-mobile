package dev.loveplus.content;

import android.app.Activity;
import android.app.AlarmManager;
import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.media.AudioAttributes;
import android.media.RingtoneManager;
import android.net.Uri;
import android.os.Build;
import com.unity3d.player.UnityPlayer;

/**
 * Zero-dependency Android local notifications for L+ Mode alarm and countdown timer
 * using AlarmManager + NotificationManager so notifications fire while locked or backgrounded.
 */
public final class LocalNotifications {
    private static final String CHANNEL_ID = "loveplus_lplus_time_tools";
    private static final String CHANNEL_NAME = "LovePlus L+ 闹钟与定时器";
    private static final String EXTRA_ID = "notification_id";
    private static final String EXTRA_TITLE = "notification_title";
    private static final String EXTRA_BODY = "notification_body";
    private static final String POST_NOTIFICATIONS_PERMISSION = "android.permission.POST_NOTIFICATIONS";
    private static final int PERMISSION_REQUEST_CODE = 5731;

    private LocalNotifications() {}

    public static void setLplusForegroundActive(boolean active) {
        GraphicsActivity.setLplusForegroundActive(active);
    }

    public static void requestPermissionIfNeeded() {
        if (Build.VERSION.SDK_INT < 33) return;
        final Activity activity = UnityPlayer.currentActivity;
        if (activity == null) return;
        if (activity.checkSelfPermission(POST_NOTIFICATIONS_PERMISSION) == PackageManager.PERMISSION_GRANTED) {
            return;
        }
        activity.runOnUiThread(() -> {
            try {
                if (activity.checkSelfPermission(POST_NOTIFICATIONS_PERMISSION) != PackageManager.PERMISSION_GRANTED) {
                    activity.requestPermissions(new String[]{POST_NOTIFICATIONS_PERMISSION}, PERMISSION_REQUEST_CODE);
                }
            } catch (Throwable ignored) {
            }
        });
    }

    public static void schedule(int id, long triggerAtEpochMillis, String title, String body) {
        Activity activity = UnityPlayer.currentActivity;
        if (activity == null) return;
        Context context = activity.getApplicationContext();
        ensureChannel(context);

        AlarmManager alarmManager = (AlarmManager) context.getSystemService(Context.ALARM_SERVICE);
        if (alarmManager == null) return;

        Intent intent = new Intent(context, Receiver.class);
        intent.setAction("dev.loveplus.content.LPLUS_LOCAL_NOTIFICATION_" + id);
        intent.putExtra(EXTRA_ID, id);
        intent.putExtra(EXTRA_TITLE, title != null ? title : "LovePlus");
        intent.putExtra(EXTRA_BODY, body != null ? body : "");

        int flags = PendingIntent.FLAG_UPDATE_CURRENT | (Build.VERSION.SDK_INT >= 23 ? PendingIntent.FLAG_IMMUTABLE : 0);
        PendingIntent pending = PendingIntent.getBroadcast(context, id, intent, flags);

        long targetMillis = Math.max(System.currentTimeMillis() + 1000L, triggerAtEpochMillis);
        try {
            if (Build.VERSION.SDK_INT >= 31) {
                if (alarmManager.canScheduleExactAlarms()) {
                    alarmManager.setExactAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, targetMillis, pending);
                } else {
                    alarmManager.setAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, targetMillis, pending);
                }
            } else if (Build.VERSION.SDK_INT >= 23) {
                alarmManager.setExactAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, targetMillis, pending);
            } else {
                alarmManager.setExact(AlarmManager.RTC_WAKEUP, targetMillis, pending);
            }
        } catch (SecurityException fallback) {
            if (Build.VERSION.SDK_INT >= 23) {
                alarmManager.setAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, targetMillis, pending);
            } else {
                alarmManager.set(AlarmManager.RTC_WAKEUP, targetMillis, pending);
            }
        }
    }

    public static void cancel(int id) {
        Activity activity = UnityPlayer.currentActivity;
        if (activity == null) return;
        Context context = activity.getApplicationContext();

        AlarmManager alarmManager = (AlarmManager) context.getSystemService(Context.ALARM_SERVICE);
        if (alarmManager != null) {
            Intent intent = new Intent(context, Receiver.class);
            intent.setAction("dev.loveplus.content.LPLUS_LOCAL_NOTIFICATION_" + id);
            int flags = PendingIntent.FLAG_NO_CREATE | (Build.VERSION.SDK_INT >= 23 ? PendingIntent.FLAG_IMMUTABLE : 0);
            PendingIntent pending = PendingIntent.getBroadcast(context, id, intent, flags);
            if (pending != null) {
                alarmManager.cancel(pending);
                pending.cancel();
            }
        }

        NotificationManager nm = (NotificationManager) context.getSystemService(Context.NOTIFICATION_SERVICE);
        if (nm != null) {
            nm.cancel(id);
        }
    }

    static void ensureChannel(Context context) {
        if (Build.VERSION.SDK_INT < 26) return;
        NotificationManager nm = (NotificationManager) context.getSystemService(Context.NOTIFICATION_SERVICE);
        if (nm == null) return;
        if (nm.getNotificationChannel(CHANNEL_ID) != null) return;

        NotificationChannel channel = new NotificationChannel(
                CHANNEL_ID, CHANNEL_NAME, NotificationManager.IMPORTANCE_HIGH);
        channel.enableVibration(true);
        Uri sound = RingtoneManager.getDefaultUri(RingtoneManager.TYPE_ALARM);
        if (sound == null) {
            sound = RingtoneManager.getDefaultUri(RingtoneManager.TYPE_NOTIFICATION);
        }
        if (sound != null) {
            AudioAttributes attrs = new AudioAttributes.Builder()
                    .setUsage(AudioAttributes.USAGE_ALARM)
                    .setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION)
                    .build();
            channel.setSound(sound, attrs);
        }
        nm.createNotificationChannel(channel);
    }

    public static final class Receiver extends BroadcastReceiver {
        @Override
        public void onReceive(Context context, Intent intent) {
            if (context == null || intent == null) return;
            // Suppress duplicate OS toast when the player is actively watching L+ in foreground.
            if (GraphicsActivity.isLplusForegroundActive()) return;

            ensureChannel(context);
            NotificationManager nm = (NotificationManager) context.getSystemService(Context.NOTIFICATION_SERVICE);
            if (nm == null) return;

            int id = intent.getIntExtra(EXTRA_ID, 573101);
            String title = intent.getStringExtra(EXTRA_TITLE);
            String body = intent.getStringExtra(EXTRA_BODY);

            int icon = context.getApplicationInfo() != null && context.getApplicationInfo().icon != 0
                    ? context.getApplicationInfo().icon
                    : android.R.drawable.ic_lock_idle_alarm;

            Notification.Builder builder = Build.VERSION.SDK_INT >= 26
                    ? new Notification.Builder(context, CHANNEL_ID)
                    : new Notification.Builder(context);
            builder.setSmallIcon(icon)
                    .setContentTitle(title != null ? title : "LovePlus")
                    .setContentText(body != null ? body : "")
                    .setAutoCancel(true)
                    .setWhen(System.currentTimeMillis())
                    .setShowWhen(true);

            if (Build.VERSION.SDK_INT >= 21) {
                builder.setCategory(Notification.CATEGORY_ALARM)
                        .setVisibility(Notification.VISIBILITY_PUBLIC);
            }
            if (Build.VERSION.SDK_INT < 26) {
                builder.setPriority(Notification.PRIORITY_HIGH)
                        .setDefaults(Notification.DEFAULT_ALL);
            }

            Intent launchIntent = context.getPackageManager().getLaunchIntentForPackage(context.getPackageName());
            if (launchIntent != null) {
                launchIntent.addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP | Intent.FLAG_ACTIVITY_CLEAR_TOP);
                int piFlags = PendingIntent.FLAG_UPDATE_CURRENT
                        | (Build.VERSION.SDK_INT >= 23 ? PendingIntent.FLAG_IMMUTABLE : 0);
                PendingIntent contentIntent = PendingIntent.getActivity(context, id, launchIntent, piFlags);
                builder.setContentIntent(contentIntent);
            }

            nm.notify(id, builder.build());
        }
    }
}
