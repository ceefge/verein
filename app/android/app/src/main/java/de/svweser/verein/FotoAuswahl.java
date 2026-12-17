package de.svweser.verein;

import android.Manifest;
import android.content.ContentResolver;
import android.content.ContentUris;
import android.content.Context;
import android.content.pm.PackageManager;
import android.database.Cursor;
import android.net.Uri;
import android.os.Build;
import android.provider.DocumentsContract;
import android.provider.MediaStore;
import android.provider.OpenableColumns;
import android.util.Log;
import android.webkit.ValueCallback;
import android.webkit.WebView;
import androidx.activity.result.ActivityResultLauncher;
import androidx.activity.result.contract.ActivityResultContracts;
import androidx.core.content.ContextCompat;
import androidx.core.content.FileProvider;
import com.getcapacitor.Bridge;
import com.getcapacitor.BridgeWebChromeClient;
import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.io.OutputStream;
import java.util.ArrayList;
import java.util.List;
import java.util.UUID;

/**
 * Dateiauswahl der Web-App mit Original-Fotos: Android entfernt seit Version 10 die GPS-Position aus Bildern, die eine App
 * aus der Galerie bekommt – außer sie hat „Ortsangaben in Fotos“ und fordert ausdrücklich das Original an
 * (MediaStore.setRequireOriginal). Ausgewählte Bilder werden deshalb über ihren Eintrag in der Mediathek im Original gelesen,
 * in den Cache kopiert und so an die Web-App gegeben; geht das nicht (Cloud-Foto, keine Erlaubnis), bleibt es bei der Auswahl.
 */
public class FotoAuswahl extends BridgeWebChromeClient {

    private static final String TAG = "FotoAuswahl";
    private final Bridge bridge;
    private final ActivityResultLauncher<String[]> erlaubnis;
    private Runnable nachErlaubnis;

    public FotoAuswahl(Bridge bridge) {
        super(bridge);
        this.bridge = bridge;
        this.erlaubnis = bridge.registerForActivityResult(new ActivityResultContracts.RequestMultiplePermissions(), (ergebnis) -> {
            Runnable weiter = nachErlaubnis;
            nachErlaubnis = null;
            if (weiter != null) weiter.run();
        });
    }

    @Override
    public boolean onShowFileChooser(WebView webView, ValueCallback<Uri[]> rueckruf, FileChooserParams params) {
        ValueCallback<Uri[]> huelle = (uris) -> {
            if (uris == null || uris.length == 0 || Build.VERSION.SDK_INT < Build.VERSION_CODES.Q) {
                rueckruf.onReceiveValue(uris);
                return;
            }
            new Thread(() -> {
                Uri[] neu = originale(uris);
                bridge.getActivity().runOnUiThread(() -> rueckruf.onReceiveValue(neu));
            }).start();
        };

        String[] fehlt = fehlendeErlaubnisse(params);
        if (fehlt.length > 0) {
            nachErlaubnis = () -> FotoAuswahl.super.onShowFileChooser(webView, huelle, params);
            erlaubnis.launch(fehlt);
            return true;
        }
        return super.onShowFileChooser(webView, huelle, params);
    }

    /** Zugriff auf Fotos und deren Ortsangaben – nur wenn Bilder gewählt werden können und erst ab Android 10. */
    private String[] fehlendeErlaubnisse(FileChooserParams params) {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.Q || params.isCaptureEnabled()) return new String[0];
        boolean bilder = false;
        for (String typ : params.getAcceptTypes()) {
            if (typ == null || typ.isEmpty() || typ.startsWith("image") || typ.equals("*/*") || typ.startsWith(".jp") || typ.startsWith(".heic")) {
                bilder = true;
            }
        }
        if (!bilder) return new String[0];
        List<String> noetig = new ArrayList<>();
        noetig.add(Build.VERSION.SDK_INT >= 33 ? "android.permission.READ_MEDIA_IMAGES" : Manifest.permission.READ_EXTERNAL_STORAGE);
        noetig.add(Manifest.permission.ACCESS_MEDIA_LOCATION);
        List<String> fehlt = new ArrayList<>();
        Context ctx = bridge.getContext();
        for (String e : noetig) {
            if (ContextCompat.checkSelfPermission(ctx, e) != PackageManager.PERMISSION_GRANTED) fehlt.add(e);
        }
        return fehlt.toArray(new String[0]);
    }

    private Uri[] originale(Uri[] uris) {
        Context ctx = bridge.getContext();
        File ordner = new File(ctx.getCacheDir(), "auswahl");
        loeschen(ordner);
        Uri[] ergebnis = new Uri[uris.length];
        for (int i = 0; i < uris.length; i++) {
            ergebnis[i] = uris[i];
            try {
                Uri kopie = original(ctx, uris[i], ordner);
                if (kopie != null) ergebnis[i] = kopie;
            } catch (Exception e) {
                Log.w(TAG, "Original nicht lesbar: " + e.getMessage());
            }
        }
        return ergebnis;
    }

    private Uri original(Context ctx, Uri uri, File ordner) throws Exception {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.Q) return null;
        Uri medium = mediathek(uri);
        if (medium == null) return null;
        ContentResolver cr = ctx.getContentResolver();
        String name = name(cr, uri, OpenableColumns.DISPLAY_NAME);
        String nameMedium = name(cr, medium, MediaStore.MediaColumns.DISPLAY_NAME);
        // Sicherstellen, dass der Eintrag in der Mediathek wirklich dasselbe Bild ist.
        if (name != null && nameMedium != null && !name.equals(nameMedium)) return null;
        if (name == null) name = nameMedium != null ? nameMedium : "foto.jpg";
        File ziel = new File(new File(ordner, UUID.randomUUID().toString()), name.replaceAll("[\\\\/:*?\"<>|]", "_"));
        if (!ziel.getParentFile().mkdirs() && !ziel.getParentFile().isDirectory()) return null;
        try (InputStream in = cr.openInputStream(MediaStore.setRequireOriginal(medium)); OutputStream out = new FileOutputStream(ziel)) {
            if (in == null) return null;
            byte[] puffer = new byte[64 * 1024];
            int n;
            while ((n = in.read(puffer)) > 0) out.write(puffer, 0, n);
        }
        return FileProvider.getUriForFile(ctx, ctx.getPackageName() + ".fileprovider", ziel);
    }

    /** Eintrag des Bildes in der Mediathek (Galerie, Fotoauswahl, „Bilder“ in Dateien); sonst null. */
    private static Uri mediathek(Uri uri) {
        String autoritaet = uri.getAuthority();
        String id = null;
        if ("media".equals(autoritaet)) {
            if (uri.getPath() != null && uri.getPath().contains("/video/")) return null;
            id = uri.getLastPathSegment();
        } else if ("com.android.providers.media.documents".equals(autoritaet)) {
            String dok = DocumentsContract.getDocumentId(uri);
            if (dok != null && dok.startsWith("image:")) id = dok.substring(6);
        }
        if (id == null || !id.matches("\\d+")) return null;
        return ContentUris.withAppendedId(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, Long.parseLong(id));
    }

    private static String name(ContentResolver cr, Uri uri, String spalte) {
        try (Cursor c = cr.query(uri, new String[] { spalte }, null, null, null)) {
            if (c != null && c.moveToFirst() && !c.isNull(0)) return c.getString(0);
        } catch (Exception e) {
            // nicht lesbar
        }
        return null;
    }

    private static void loeschen(File f) {
        File[] kinder = f.listFiles();
        if (kinder != null) for (File k : kinder) loeschen(k);
        //noinspection ResultOfMethodCallIgnored
        f.delete();
    }
}
