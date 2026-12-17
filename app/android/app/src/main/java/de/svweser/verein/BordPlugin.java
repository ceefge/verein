package de.svweser.verein;

import android.Manifest;
import android.os.Bundle;
import com.getcapacitor.JSObject;
import com.getcapacitor.PermissionState;
import com.getcapacitor.Plugin;
import com.getcapacitor.PluginCall;
import com.getcapacitor.PluginMethod;
import com.getcapacitor.annotation.CapacitorPlugin;
import com.getcapacitor.annotation.Permission;
import com.getcapacitor.annotation.PermissionCallback;

/**
 * Brücke der Web-App zum {@link BordDienst}: Aufzeichnung starten/beenden, Ankerwache setzen/aufheben, Alarm aus, Stand.
 * Fragt vorher nach Standort und Mitteilungen.
 */
@CapacitorPlugin(
    name = "Bord",
    permissions = {
        @Permission(alias = "standort", strings = { Manifest.permission.ACCESS_FINE_LOCATION, Manifest.permission.ACCESS_COARSE_LOCATION }),
        @Permission(alias = "mitteilungen", strings = { "android.permission.POST_NOTIFICATIONS" }),
    }
)
public class BordPlugin extends Plugin {

    private boolean erlaubt() {
        return getPermissionState("standort") == PermissionState.GRANTED;
    }

    private boolean erlaubnisHolen(PluginCall call) {
        if (erlaubt()) return true;
        requestPermissionForAliases(new String[] { "standort", "mitteilungen" }, call, "nachErlaubnis");
        return false;
    }

    @PermissionCallback
    private void nachErlaubnis(PluginCall call) {
        if (!erlaubt()) {
            call.reject("Ohne Standort-Erlaubnis geht das nicht (Einstellungen → Apps → Verein → Berechtigungen).");
            return;
        }
        if ("aufzeichnen".equals(call.getMethodName())) aufzeichnenJetzt(call);
        else if ("ankerSetzen".equals(call.getMethodName())) ankerJetzt(call);
    }

    @PluginMethod
    public void aufzeichnen(PluginCall call) {
        if (erlaubnisHolen(call)) aufzeichnenJetzt(call);
    }

    private void aufzeichnenJetzt(PluginCall call) {
        String url = call.getString("url");
        String schluessel = call.getString("schluessel");
        if (url == null || schluessel == null) {
            call.reject("url und schluessel fehlen");
            return;
        }
        Bundle b = new Bundle();
        b.putString("url", url);
        b.putString("schluessel", schluessel);
        b.putString("boot", call.getString("boot", ""));
        b.putString("bootId", call.getString("bootId", ""));
        BordDienst.befehl(getContext(), BordDienst.AKTION_AUFZEICHNEN, b);
        call.resolve();
    }

    @PluginMethod
    public void aufzeichnungBeenden(PluginCall call) {
        BordDienst.befehl(getContext(), BordDienst.AKTION_AUFZEICHNUNG_AUS, null);
        call.resolve();
    }

    @PluginMethod
    public void ankerSetzen(PluginCall call) {
        if (erlaubnisHolen(call)) ankerJetzt(call);
    }

    private void ankerJetzt(PluginCall call) {
        Bundle b = new Bundle();
        b.putDouble("radius", call.getDouble("radius", 40.0));
        Double breite = call.getDouble("breite");
        Double laenge = call.getDouble("laenge");
        if (breite != null && laenge != null) {
            b.putDouble("breite", breite);
            b.putDouble("laenge", laenge);
        }
        BordDienst.befehl(getContext(), BordDienst.AKTION_ANKER, b);
        call.resolve();
    }

    @PluginMethod
    public void ankerAufheben(PluginCall call) {
        BordDienst.befehl(getContext(), BordDienst.AKTION_ANKER_AUS, null);
        call.resolve();
    }

    @PluginMethod
    public void alarmAus(PluginCall call) {
        BordDienst.befehl(getContext(), BordDienst.AKTION_ALARM_AUS, null);
        call.resolve();
    }

    @PluginMethod
    public void senden(PluginCall call) {
        if (BordDienst.laufend != null) BordDienst.befehl(getContext(), BordDienst.AKTION_SENDEN, null);
        call.resolve();
    }

    @PluginMethod
    public void stand(PluginCall call) {
        try {
            call.resolve(JSObject.fromJSONObject(BordDienst.stand(getContext())));
        } catch (Exception e) {
            call.reject(e.getMessage());
        }
    }
}
