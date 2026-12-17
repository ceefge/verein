package de.svweser.verein;

import android.Manifest;
import android.annotation.SuppressLint;
import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.PackageManager;
import android.content.pm.ServiceInfo;
import android.location.Location;
import android.location.LocationListener;
import android.location.LocationManager;
import android.media.AudioAttributes;
import android.media.MediaPlayer;
import android.media.RingtoneManager;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.IBinder;
import android.os.Looper;
import android.os.PowerManager;
import android.os.VibrationEffect;
import android.os.Vibrator;
import android.util.Log;
import androidx.core.app.NotificationCompat;
import androidx.core.app.ServiceCompat;
import androidx.core.content.ContextCompat;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import java.text.SimpleDateFormat;
import java.util.ArrayList;
import java.util.Date;
import java.util.List;
import java.util.Locale;
import java.util.TimeZone;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import org.json.JSONArray;
import org.json.JSONObject;

/**
 * Läuft im Vordergrund (Mitteilung „An Bord“), solange die Strecke aufgezeichnet wird oder die Ankerwache an ist – auch mit
 * ausgeschaltetem Bildschirm. Aufzeichnung: GPS-Punkte (ab 10 m oder 60 s Abstand) landen in einer Datei auf dem Gerät und
 * gehen alle 30 s an den Server; ohne Netz bleiben sie liegen. Antwortet der Server 410/401 (Mitfahrt beendet, Freigabe weg),
 * endet die Aufzeichnung. Ankerwache: liegt die Position dreimal hintereinander (abzüglich Ungenauigkeit) außerhalb des Kreises,
 * klingelt der Alarm (Wecker-Lautstärke, Vibration) bis „Alarm aus“; danach 2 Minuten Ruhe, dann wieder.
 */
public class BordDienst extends Service implements LocationListener {

    static final String AKTION_AUFZEICHNEN = "aufzeichnen";
    static final String AKTION_AUFZEICHNUNG_AUS = "aufzeichnungAus";
    static final String AKTION_ANKER = "anker";
    static final String AKTION_ANKER_AUS = "ankerAus";
    static final String AKTION_ALARM_AUS = "alarmAus";
    static final String AKTION_SENDEN = "senden";

    private static final String TAG = "BordDienst";
    private static final String KANAL_LAUF = "bord";
    private static final String KANAL_ALARM = "ankeralarm";
    private static final int NR_LAUF = 1;
    private static final int NR_ALARM = 2;
    private static final int MAX_WARTEND = 50_000;

    static volatile BordDienst laufend;

    private SharedPreferences einst;
    private LocationManager ortung;
    private final Handler handler = new Handler(Looper.getMainLooper());
    private final ExecutorService netz = Executors.newSingleThreadExecutor();
    private final List<JSONObject> wartend = new ArrayList<>();
    private boolean ortungAn;
    private Location letzte;
    private Location letzteAufgezeichnet;
    private long letzterFix;
    private long gesendetUm;
    private String sendeFehler;
    private boolean sendetGerade;
    private int draussen;
    private float abstand = -1;
    private boolean alarm;
    private long ruheBis;
    private boolean gpsWarnung;
    private MediaPlayer ton;
    private long mitteilungUm;

    static SharedPreferences einstellungen(Context ctx) {
        return ctx.getSharedPreferences("bord", Context.MODE_PRIVATE);
    }

    static void befehl(Context ctx, String aktion, Bundle extras) {
        Intent i = new Intent(ctx, BordDienst.class).setAction(aktion);
        if (extras != null) i.putExtras(extras);
        ContextCompat.startForegroundService(ctx, i);
    }

    @Override
    public void onCreate() {
        super.onCreate();
        laufend = this;
        einst = einstellungen(this);
        ortung = (LocationManager) getSystemService(Context.LOCATION_SERVICE);
        kanaele();
        laden();
    }

    @Override
    public IBinder onBind(Intent intent) {
        return null;
    }

    @Override
    public int onStartCommand(Intent intent, int flags, int startId) {
        // Zuerst in den Vordergrund (Pflicht binnen Sekunden nach startForegroundService), dann auswerten.
        if (!vordergrund()) {
            stopSelf();
            return START_NOT_STICKY;
        }
        String aktion = intent != null ? intent.getAction() : null;
        Bundle x = intent != null && intent.getExtras() != null ? intent.getExtras() : new Bundle();
        SharedPreferences.Editor e = einst.edit();
        if (AKTION_AUFZEICHNEN.equals(aktion)) {
            e.putBoolean("aufzeichnung", true)
                .putString("url", x.getString("url"))
                .putString("schluessel", x.getString("schluessel"))
                .putString("boot", x.getString("boot", ""))
                .putString("bootId", x.getString("bootId", ""));
            sendeFehler = null;
            letzteAufgezeichnet = null;
        } else if (AKTION_AUFZEICHNUNG_AUS.equals(aktion)) {
            e.putBoolean("aufzeichnung", false);
            senden();
        } else if (AKTION_ANKER.equals(aktion)) {
            e.putBoolean("anker", true).putFloat("radius", (float) x.getDouble("radius", 40));
            if (x.containsKey("breite") && x.containsKey("laenge")) {
                e.putString("ankerBreite", String.valueOf(x.getDouble("breite"))).putString("ankerLaenge", String.valueOf(x.getDouble("laenge")));
            } else {
                // „Hier“: beim nächsten genauen Fix (oder sofort, wenn schon einer da ist).
                e.remove("ankerBreite").remove("ankerLaenge");
            }
            draussen = 0;
            alarm = false;
            ruheBis = 0;
            gpsWarnung = false;
            tonAus();
        } else if (AKTION_ANKER_AUS.equals(aktion)) {
            e.putBoolean("anker", false);
            alarm = false;
            tonAus();
            abstand = -1;
        } else if (AKTION_ALARM_AUS.equals(aktion)) {
            alarm = false;
            draussen = 0;
            ruheBis = System.currentTimeMillis() + 120_000;
            tonAus();
        } else if (AKTION_SENDEN.equals(aktion)) {
            senden();
        }
        e.apply();
        if (!einst.getBoolean("anker", false) && !einst.getBoolean("aufzeichnung", false)) {
            // Nichts mehr zu tun – Rest noch senden, dann beenden.
            beenden();
            return START_NOT_STICKY;
        }
        if (einst.getBoolean("anker", false) && !einst.contains("ankerBreite") && letzte != null && System.currentTimeMillis() - letzterFix < 30_000
            && letzte.getAccuracy() <= 30) {
            ankerHier(letzte);
        }
        ortungStarten();
        mitteilung(true);
        return START_STICKY;
    }

    private boolean vordergrund() {
        try {
            int typ = Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q ? ServiceInfo.FOREGROUND_SERVICE_TYPE_LOCATION : 0;
            ServiceCompat.startForeground(this, NR_LAUF, bauen(), typ);
            return true;
        } catch (Exception ex) {
            Log.w(TAG, "Vordergrund nicht möglich: " + ex.getMessage());
            return false;
        }
    }

    private void beenden() {
        ortungStoppen();
        handler.removeCallbacks(taktLauf);
        tonAus();
        ((NotificationManager) getSystemService(NOTIFICATION_SERVICE)).cancel(NR_ALARM);
        if (!wartend.isEmpty() && einst.getString("url", null) != null) senden();
        ServiceCompat.stopForeground(this, ServiceCompat.STOP_FOREGROUND_REMOVE);
        stopSelf();
    }

    @Override
    public void onDestroy() {
        ortungStoppen();
        handler.removeCallbacks(taktLauf);
        tonAus();
        netz.shutdown();
        if (laufend == this) laufend = null;
        super.onDestroy();
    }

    // ---------- Ortung ----------

    @SuppressLint("MissingPermission")
    private void ortungStarten() {
        if (ortungAn) return;
        if (ContextCompat.checkSelfPermission(this, Manifest.permission.ACCESS_FINE_LOCATION) != PackageManager.PERMISSION_GRANTED) {
            sendeFehler = "Standort nicht erlaubt";
            return;
        }
        try {
            ortung.requestLocationUpdates(LocationManager.GPS_PROVIDER, 2000, 0, this, Looper.getMainLooper());
            ortungAn = true;
        } catch (Exception ex) {
            Log.w(TAG, "GPS nicht verfügbar: " + ex.getMessage());
            sendeFehler = "GPS nicht verfügbar";
        }
        takt();
    }

    private void ortungStoppen() {
        if (!ortungAn) return;
        ortung.removeUpdates(this);
        ortungAn = false;
    }

    /** Alle 30 s: senden, GPS-Ausfall bei Ankerwache melden, Mitteilung auffrischen. */
    private final Runnable taktLauf = new Runnable() {
        @Override
        public void run() {
            senden();
            if (einst.getBoolean("anker", false) && System.currentTimeMillis() - letzterFix > 120_000 && !gpsWarnung) {
                gpsWarnung = true;
                warnung("Ankerwache: kein GPS", "Seit 2 Minuten keine Position – die Ankerwache kann nicht prüfen.");
            }
            mitteilung(true);
            handler.postDelayed(this, 30_000);
        }
    };

    private void takt() {
        handler.removeCallbacks(taktLauf);
        handler.postDelayed(taktLauf, 30_000);
    }

    @Override
    public void onLocationChanged(Location ort) {
        letzte = ort;
        letzterFix = System.currentTimeMillis();
        if (gpsWarnung) {
            gpsWarnung = false;
            ((NotificationManager) getSystemService(NOTIFICATION_SERVICE)).cancel(NR_ALARM);
        }
        if (einst.getBoolean("aufzeichnung", false)) aufzeichnen(ort);
        if (einst.getBoolean("anker", false)) ankerPruefen(ort);
        mitteilung(false);
    }

    @Override
    public void onProviderEnabled(String provider) {}

    @Override
    public void onProviderDisabled(String provider) {}

    @Override
    @SuppressWarnings("deprecation")
    public void onStatusChanged(String provider, int status, Bundle extras) {}

    // ---------- Aufzeichnung ----------

    private void aufzeichnen(Location ort) {
        if (ort.getAccuracy() > 50) return;
        if (letzteAufgezeichnet != null && ort.distanceTo(letzteAufgezeichnet) < 10 && ort.getTime() - letzteAufgezeichnet.getTime() < 60_000) return;
        letzteAufgezeichnet = ort;
        try {
            JSONObject p = new JSONObject();
            p.put("zeit", iso(ort.getTime()));
            p.put("breite", ort.getLatitude());
            p.put("laenge", ort.getLongitude());
            if (ort.hasAccuracy()) p.put("genauigkeit", ort.getAccuracy());
            if (ort.hasSpeed()) p.put("fahrt", ort.getSpeed());
            if (ort.hasBearing()) p.put("kurs", ort.getBearing());
            synchronized (wartend) {
                wartend.add(p);
                while (wartend.size() > MAX_WARTEND) wartend.remove(0);
            }
            speichern();
            if (wartend.size() >= 30) senden();
        } catch (Exception ex) {
            Log.w(TAG, "Punkt nicht gespeichert: " + ex.getMessage());
        }
    }

    private static String iso(long ms) {
        SimpleDateFormat f = new SimpleDateFormat("yyyy-MM-dd'T'HH:mm:ss.SSS'Z'", Locale.ROOT);
        f.setTimeZone(TimeZone.getTimeZone("UTC"));
        return f.format(new Date(ms));
    }

    private void senden() {
        final String url = einst.getString("url", null);
        final String schluessel = einst.getString("schluessel", null);
        if (url == null || schluessel == null || sendetGerade) return;
        final List<JSONObject> teil;
        synchronized (wartend) {
            if (wartend.isEmpty()) return;
            teil = new ArrayList<>(wartend.subList(0, Math.min(500, wartend.size())));
        }
        sendetGerade = true;
        netz.execute(() -> {
            int status = 0;
            try {
                JSONObject body = new JSONObject().put("punkte", new JSONArray(teil));
                HttpURLConnection c = (HttpURLConnection) new URL(url).openConnection();
                c.setRequestMethod("POST");
                c.setConnectTimeout(15_000);
                c.setReadTimeout(20_000);
                c.setDoOutput(true);
                c.setRequestProperty("Content-Type", "application/json");
                c.setRequestProperty("X-Bord-Schluessel", schluessel);
                try (OutputStream out = c.getOutputStream()) {
                    out.write(body.toString().getBytes(StandardCharsets.UTF_8));
                }
                status = c.getResponseCode();
                c.disconnect();
            } catch (Exception ex) {
                Log.i(TAG, "Senden fehlgeschlagen (später erneut): " + ex.getMessage());
            }
            final int s = status;
            handler.post(() -> nachSenden(s, teil.size()));
        });
    }

    private void nachSenden(int status, int anzahl) {
        sendetGerade = false;
        if (status == 200 || status == 410 || status == 401 || status == 400) {
            synchronized (wartend) {
                wartend.subList(0, Math.min(anzahl, wartend.size())).clear();
            }
            speichern();
            gesendetUm = System.currentTimeMillis();
            sendeFehler = null;
        } else {
            sendeFehler = status == 0 ? "kein Netz" : "Server " + status;
        }
        if (status == 410 || status == 401) {
            // Mitfahrt beendet oder Freigabe entzogen: Aufzeichnung endet hier.
            synchronized (wartend) {
                wartend.clear();
            }
            speichern();
            einst.edit().putBoolean("aufzeichnung", false).remove("schluessel").apply();
            sendeFehler = status == 410 ? "Fahrt beendet" : "nicht mehr berechtigt";
            if (!einst.getBoolean("anker", false)) {
                beenden();
                return;
            }
        } else if (status == 200 && !wartend.isEmpty()) {
            senden();
        }
        if (!einst.getBoolean("aufzeichnung", false) && !einst.getBoolean("anker", false) && wartend.isEmpty()) {
            beenden();
            return;
        }
        mitteilung(true);
    }

    private File datei() {
        return new File(getFilesDir(), "bord-punkte.json");
    }

    private void speichern() {
        try {
            JSONArray a;
            synchronized (wartend) {
                a = new JSONArray(wartend);
            }
            try (OutputStream out = new FileOutputStream(datei())) {
                out.write(a.toString().getBytes(StandardCharsets.UTF_8));
            }
        } catch (Exception ex) {
            Log.w(TAG, "Warteschlange nicht gespeichert: " + ex.getMessage());
        }
    }

    private void laden() {
        File f = datei();
        if (!f.exists()) return;
        try (InputStream in = new FileInputStream(f)) {
            byte[] b = new byte[(int) f.length()];
            int gelesen = 0;
            while (gelesen < b.length) {
                int n = in.read(b, gelesen, b.length - gelesen);
                if (n < 0) break;
                gelesen += n;
            }
            JSONArray a = new JSONArray(new String(b, 0, gelesen, StandardCharsets.UTF_8));
            synchronized (wartend) {
                for (int i = 0; i < a.length(); i++) wartend.add(a.getJSONObject(i));
            }
        } catch (Exception ex) {
            Log.w(TAG, "Warteschlange nicht lesbar: " + ex.getMessage());
        }
    }

    // ---------- Ankerwache ----------

    private void ankerHier(Location ort) {
        einst.edit().putString("ankerBreite", String.valueOf(ort.getLatitude())).putString("ankerLaenge", String.valueOf(ort.getLongitude())).apply();
    }

    private void ankerPruefen(Location ort) {
        if (!einst.contains("ankerBreite")) {
            if (ort.getAccuracy() <= 30) ankerHier(ort);
            return;
        }
        if (ort.getAccuracy() > 50) return;
        float[] d = new float[1];
        Location.distanceBetween(Double.parseDouble(einst.getString("ankerBreite", "0")), Double.parseDouble(einst.getString("ankerLaenge", "0")),
            ort.getLatitude(), ort.getLongitude(), d);
        abstand = d[0];
        float radius = einst.getFloat("radius", 40);
        if (abstand - ort.getAccuracy() > radius) draussen++;
        else draussen = 0;
        if (draussen >= 3 && !alarm && System.currentTimeMillis() >= ruheBis) alarmStarten();
    }

    private void alarmStarten() {
        alarm = true;
        try {
            Uri klang = RingtoneManager.getDefaultUri(RingtoneManager.TYPE_ALARM);
            if (klang == null) klang = RingtoneManager.getDefaultUri(RingtoneManager.TYPE_RINGTONE);
            ton = new MediaPlayer();
            ton.setAudioAttributes(new AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_ALARM)
                .setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION).build());
            ton.setDataSource(this, klang);
            ton.setLooping(true);
            ton.setWakeMode(this, PowerManager.PARTIAL_WAKE_LOCK);
            ton.prepare();
            ton.start();
        } catch (Exception ex) {
            Log.w(TAG, "Alarmton nicht abspielbar: " + ex.getMessage());
        }
        Vibrator v = (Vibrator) getSystemService(Context.VIBRATOR_SERVICE);
        if (v != null && v.hasVibrator()) {
            long[] muster = { 0, 800, 400, 800, 400 };
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) v.vibrate(VibrationEffect.createWaveform(muster, 1));
            else v.vibrate(muster, 1);
        }
        Intent aus = new Intent(this, BordDienst.class).setAction(AKTION_ALARM_AUS);
        PendingIntent ausPi = PendingIntent.getService(this, 2, aus, PendingIntent.FLAG_IMMUTABLE | PendingIntent.FLAG_UPDATE_CURRENT);
        Notification n = new NotificationCompat.Builder(this, KANAL_ALARM)
            .setSmallIcon(android.R.drawable.ic_dialog_alert)
            .setContentTitle("⚓ Anker slippt!")
            .setContentText(String.format(Locale.GERMANY, "%.0f m vom Ankerplatz (Kreis %.0f m)", abstand, einst.getFloat("radius", 40)))
            .setPriority(NotificationCompat.PRIORITY_MAX)
            .setCategory(NotificationCompat.CATEGORY_ALARM)
            .setOngoing(true)
            .setContentIntent(oeffnen())
            .setFullScreenIntent(oeffnen(), true)
            .addAction(0, "Alarm aus", ausPi)
            .build();
        ((NotificationManager) getSystemService(NOTIFICATION_SERVICE)).notify(NR_ALARM, n);
    }

    private void tonAus() {
        if (ton != null) {
            try {
                ton.stop();
            } catch (Exception ignored) {
                // schon aus
            }
            ton.release();
            ton = null;
        }
        Vibrator v = (Vibrator) getSystemService(Context.VIBRATOR_SERVICE);
        if (v != null) v.cancel();
        if (!gpsWarnung) ((NotificationManager) getSystemService(NOTIFICATION_SERVICE)).cancel(NR_ALARM);
    }

    private void warnung(String titel, String text) {
        Notification n = new NotificationCompat.Builder(this, KANAL_ALARM)
            .setSmallIcon(android.R.drawable.ic_dialog_alert)
            .setContentTitle(titel)
            .setContentText(text)
            .setPriority(NotificationCompat.PRIORITY_HIGH)
            .setDefaults(NotificationCompat.DEFAULT_ALL)
            .setContentIntent(oeffnen())
            .build();
        ((NotificationManager) getSystemService(NOTIFICATION_SERVICE)).notify(NR_ALARM, n);
    }

    // ---------- Mitteilungen ----------

    private void kanaele() {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.O) return;
        NotificationManager nm = getSystemService(NotificationManager.class);
        NotificationChannel lauf = new NotificationChannel(KANAL_LAUF, "An Bord (Aufzeichnung, Ankerwache)", NotificationManager.IMPORTANCE_LOW);
        lauf.setShowBadge(false);
        nm.createNotificationChannel(lauf);
        NotificationChannel alarmKanal = new NotificationChannel(KANAL_ALARM, "Ankeralarm", NotificationManager.IMPORTANCE_HIGH);
        alarmKanal.setSound(null, null); // Ton spielt der Dienst selbst (Wecker-Lautstärke, in Schleife).
        alarmKanal.enableVibration(false);
        alarmKanal.setBypassDnd(true);
        nm.createNotificationChannel(alarmKanal);
    }

    private PendingIntent oeffnen() {
        Intent i = new Intent(this, MainActivity.class).setFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_SINGLE_TOP);
        return PendingIntent.getActivity(this, 1, i, PendingIntent.FLAG_IMMUTABLE | PendingIntent.FLAG_UPDATE_CURRENT);
    }

    private Notification bauen() {
        List<String> teile = new ArrayList<>();
        SharedPreferences s = einst != null ? einst : einstellungen(this);
        if (s.getBoolean("aufzeichnung", false)) {
            String t = "Strecke wird aufgezeichnet";
            int n;
            synchronized (wartend) {
                n = wartend.size();
            }
            if (n > 0) t += " · " + n + " wartend" + (sendeFehler != null ? " (" + sendeFehler + ")" : "");
            teile.add(t);
        }
        if (s.getBoolean("anker", false)) {
            if (!s.contains("ankerBreite")) teile.add("Ankerwache: warte auf genaue Position …");
            else teile.add(String.format(Locale.GERMANY, "Ankerwache %.0f m%s", s.getFloat("radius", 40),
                abstand >= 0 ? String.format(Locale.GERMANY, " · Abstand %.0f m", abstand) : ""));
        }
        String boot = s.getString("boot", "");
        return new NotificationCompat.Builder(this, KANAL_LAUF)
            .setSmallIcon(android.R.drawable.ic_menu_mylocation)
            .setContentTitle(boot.isEmpty() ? "An Bord" : "An Bord · " + boot)
            .setContentText(teile.isEmpty() ? "Bereit" : String.join(" · ", teile))
            .setOngoing(true)
            .setOnlyAlertOnce(true)
            .setContentIntent(oeffnen())
            .build();
    }

    private void mitteilung(boolean sofort) {
        long jetzt = System.currentTimeMillis();
        if (!sofort && jetzt - mitteilungUm < 5000) return;
        mitteilungUm = jetzt;
        ((NotificationManager) getSystemService(NOTIFICATION_SERVICE)).notify(NR_LAUF, bauen());
    }

    // ---------- Stand für die Web-App ----------

    static JSONObject stand(Context ctx) {
        SharedPreferences s = einstellungen(ctx);
        BordDienst d = laufend;
        JSONObject o = new JSONObject();
        try {
            o.put("aufzeichnung", s.getBoolean("aufzeichnung", false));
            o.put("bootId", s.getString("bootId", ""));
            o.put("boot", s.getString("boot", ""));
            o.put("anker", s.getBoolean("anker", false));
            o.put("radius", s.getFloat("radius", 40));
            if (s.contains("ankerBreite")) {
                o.put("ankerBreite", Double.parseDouble(s.getString("ankerBreite", "0")));
                o.put("ankerLaenge", Double.parseDouble(s.getString("ankerLaenge", "0")));
            }
            if (d != null) {
                synchronized (d.wartend) {
                    o.put("wartend", d.wartend.size());
                }
                o.put("alarm", d.alarm);
                if (d.abstand >= 0) o.put("abstand", d.abstand);
                if (d.sendeFehler != null) o.put("fehler", d.sendeFehler);
                if (d.gesendetUm > 0) o.put("gesendet", iso(d.gesendetUm));
                if (d.letzte != null) {
                    o.put("breite", d.letzte.getLatitude());
                    o.put("laenge", d.letzte.getLongitude());
                    o.put("genauigkeit", d.letzte.getAccuracy());
                    o.put("zeit", iso(d.letzte.getTime()));
                }
            }
        } catch (Exception ignored) {
            // JSON mit festen Schlüsseln
        }
        return o;
    }
}
