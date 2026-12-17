package de.svweser.verein;

import android.os.Bundle;
import com.getcapacitor.BridgeActivity;

public class MainActivity extends BridgeActivity {

    @Override
    public void onCreate(Bundle savedInstanceState) {
        // Aufzeichnung der Strecke und Ankerwache im Hintergrund (BordDienst), aus der Web-App gesteuert.
        registerPlugin(BordPlugin.class);
        super.onCreate(savedInstanceState);
        // Dateiauswahl, die bei Fotos das Original mit GPS-Position liefert (Android entfernt sie sonst).
        bridge.getWebView().setWebChromeClient(new FotoAuswahl(bridge));
    }
}
