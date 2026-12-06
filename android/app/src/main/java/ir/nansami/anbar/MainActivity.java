package ir.nansami.anbar;

import android.app.Activity;
import android.content.ContentValues;
import android.content.Context;
import android.content.Intent;
import android.net.ConnectivityManager;
import android.net.Network;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Environment;
import android.os.Handler;
import android.os.Looper;
import android.print.PrintAttributes;
import android.print.PrintManager;
import android.provider.MediaStore;
import android.util.Base64;
import android.view.ViewGroup;
import android.webkit.CookieManager;
import android.webkit.JavascriptInterface;
import android.webkit.WebChromeClient;
import android.webkit.WebResourceError;
import android.webkit.WebResourceRequest;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.Toast;

import java.io.File;
import java.io.FileOutputStream;
import java.io.OutputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

/**
 * A thin shell around the warehouse web app. Pages always come from the server, so every deploy reaches
 * the phones without reinstalling.
 *
 * Local network first, then the internet: on start, on return to the app and whenever the phone's network
 * changes, it checks within 1.5 seconds whether the local server answers. If it does, the local address is
 * used; otherwise the internet address.
 */
public class MainActivity extends Activity {

    private static final int PROBE_TIMEOUT_MS = 1500;

    private WebView web;
    private String currentBase;
    private boolean lastLoadFailed;
    private final Handler ui = new Handler(Looper.getMainLooper());
    private final ExecutorService io = Executors.newSingleThreadExecutor();
    private ConnectivityManager.NetworkCallback netCallback;
    private final Runnable recheck = () -> chooseServer(false);

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);

        web = new WebView(this);
        web.setLayoutParams(new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT));
        web.setBackgroundColor(0xFF1E2432);
        setContentView(web);

        WebSettings s = web.getSettings();
        s.setJavaScriptEnabled(true);
        s.setDomStorageEnabled(true);          // "remember me" is kept in localStorage
        s.setDatabaseEnabled(true);
        s.setTextZoom(100);
        s.setLoadWithOverviewMode(true);
        s.setUseWideViewPort(true);
        s.setUserAgentString(s.getUserAgentString() + " AnbarSamiApp/" + BuildConfig.VERSION_NAME);
        CookieManager.getInstance().setAcceptCookie(true);

        web.addJavascriptInterface(new Bridge(), "AnbarApp");
        web.setWebChromeClient(new WebChromeClient());
        web.setWebViewClient(new Client());
        web.setDownloadListener((url, ua, disposition, mime, length) -> {
            if (url.startsWith("data:")) saveDataUrl(url, "download");
            else openExternal(url);
        });

        showMessage("در حال اتصال…", false);
        chooseServer(true);
        watchNetwork();
    }

    @Override
    protected void onResume() {
        super.onResume();
        web.onResume();
        if (currentBase != null) chooseServer(false);
    }

    @Override
    protected void onPause() {
        web.onPause();
        super.onPause();
    }

    @Override
    protected void onDestroy() {
        if (netCallback != null) {
            try { getSystemService(ConnectivityManager.class).unregisterNetworkCallback(netCallback); } catch (Exception ignored) { }
        }
        io.shutdownNow();
        web.destroy();
        super.onDestroy();
    }

    @Override
    public void onBackPressed() {
        if (web.canGoBack()) web.goBack();
        else super.onBackPressed();
    }

    // ── Choosing the server ──────────────────────────────────────────────

    private void chooseServer(boolean force) {
        io.execute(() -> {
            String base = reachable(BuildConfig.LAN_URL) ? BuildConfig.LAN_URL : BuildConfig.PUBLIC_URL;
            ui.post(() -> {
                if (force || lastLoadFailed || !base.equals(currentBase)) {
                    currentBase = base;
                    lastLoadFailed = false;
                    web.loadUrl(base + "/");
                }
            });
        });
    }

    private static boolean reachable(String base) {
        HttpURLConnection c = null;
        try {
            c = (HttpURLConnection) new URL(base + "/health").openConnection();
            c.setConnectTimeout(PROBE_TIMEOUT_MS);
            c.setReadTimeout(PROBE_TIMEOUT_MS);
            c.setUseCaches(false);
            int code = c.getResponseCode();
            return code >= 200 && code < 500;
        } catch (Exception e) {
            return false;
        } finally {
            if (c != null) c.disconnect();
        }
    }

    private void watchNetwork() {
        ConnectivityManager cm = getSystemService(ConnectivityManager.class);
        if (cm == null) return;
        netCallback = new ConnectivityManager.NetworkCallback() {
            @Override public void onAvailable(Network network) { scheduleRecheck(); }
            @Override public void onLost(Network network) { scheduleRecheck(); }
        };
        try { cm.registerDefaultNetworkCallback(netCallback); } catch (Exception ignored) { }
    }

    private void scheduleRecheck() {
        ui.removeCallbacks(recheck);
        ui.postDelayed(recheck, 800); // networks flap while switching between Wi-Fi and mobile data
    }

    private boolean isOurHost(Uri u) {
        String h = u.getHost();
        if (h == null) return false;
        return h.equals(Uri.parse(BuildConfig.LAN_URL).getHost()) || h.equals(Uri.parse(BuildConfig.PUBLIC_URL).getHost());
    }

    private class Client extends WebViewClient {
        @Override
        public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
            Uri u = request.getUrl();
            String scheme = u.getScheme();
            if ("http".equals(scheme) || "https".equals(scheme)) {
                if (isOurHost(u)) return false;
            }
            openExternal(u.toString());
            return true;
        }

        @Override
        public void onReceivedError(WebView view, WebResourceRequest request, WebResourceError error) {
            if (!request.isForMainFrame()) return;
            lastLoadFailed = true;
            showMessage("اتصال به سرور انبار برقرار نشد.<br>اینترنت یا وای‌فای گوشی را بررسی کنید.", true);
        }
    }

    private void showMessage(String text, boolean retry) {
        String html = "<!DOCTYPE html><html dir='rtl'><head><meta name='viewport' content='width=device-width,initial-scale=1'>"
                + "<style>body{margin:0;min-height:100vh;display:flex;align-items:center;justify-content:center;"
                + "background:linear-gradient(135deg,#1e2432,#1a56db);font-family:sans-serif;color:#fff;text-align:center}"
                + "div{padding:2rem;line-height:2}button{margin-top:1rem;padding:.8rem 2rem;border:0;border-radius:10px;"
                + "background:#fff;color:#1a56db;font-size:1rem;font-weight:bold}</style></head><body><div>"
                + text
                + (retry ? "<br><button onclick='AnbarApp.retry()'>تلاش دوباره</button>" : "")
                + "</div></body></html>";
        web.loadDataWithBaseURL(null, html, "text/html", "utf-8", null);
    }

    private void openExternal(String url) {
        try { startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse(url))); }
        catch (Exception e) { Toast.makeText(this, "باز کردن لینک ممکن نشد", Toast.LENGTH_SHORT).show(); }
    }

    // ── Files and printing (called from wwwroot/app.js) ─────────────────

    private void saveDataUrl(String dataUrl, String fallbackName) {
        int comma = dataUrl.indexOf(',');
        if (comma < 0) return;
        String meta = dataUrl.substring(5, comma);
        String mime = meta.contains(";") ? meta.substring(0, meta.indexOf(';')) : meta;
        String ext = mime.contains("csv") ? ".csv" : mime.contains("pdf") ? ".pdf" : "";
        saveFile(dataUrl.substring(comma + 1), fallbackName + ext, mime);
    }

    private void saveFile(String base64, String name, String mime) {
        try {
            byte[] bytes = Base64.decode(base64, Base64.DEFAULT);
            if (mime == null || mime.isEmpty()) mime = "application/octet-stream";
            if (Build.VERSION.SDK_INT >= 29) {
                ContentValues v = new ContentValues();
                v.put(MediaStore.Downloads.DISPLAY_NAME, name);
                v.put(MediaStore.Downloads.MIME_TYPE, mime);
                Uri uri = getContentResolver().insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, v);
                if (uri == null) throw new IllegalStateException();
                try (OutputStream out = getContentResolver().openOutputStream(uri)) { out.write(bytes); }
            } else {
                File dir = getExternalFilesDir(Environment.DIRECTORY_DOWNLOADS);
                try (OutputStream out = new FileOutputStream(new File(dir, name))) { out.write(bytes); }
            }
            Toast.makeText(this, "فایل در پوشهٔ Download ذخیره شد: " + name, Toast.LENGTH_LONG).show();
        } catch (Exception e) {
            Toast.makeText(this, "ذخیرهٔ فایل ممکن نشد", Toast.LENGTH_LONG).show();
        }
    }

    private WebView printer; // kept as a field so it is not collected before printing starts

    private void printHtml(String html) {
        printer = new WebView(this);
        printer.setWebViewClient(new WebViewClient() {
            @Override
            public void onPageFinished(WebView view, String url) {
                PrintManager pm = (PrintManager) getSystemService(Context.PRINT_SERVICE);
                if (pm != null) pm.print("انبار سامی", view.createPrintDocumentAdapter("anbar"), new PrintAttributes.Builder().build());
            }
        });
        printer.loadDataWithBaseURL(currentBase, html, "text/html", "utf-8", null);
    }

    private class Bridge {
        @JavascriptInterface public void retry() { ui.post(() -> { showMessage("در حال اتصال…", false); chooseServer(true); }); }
        @JavascriptInterface public void saveFile(String base64, String name, String mime) { ui.post(() -> MainActivity.this.saveFile(base64, name, mime)); }
        @JavascriptInterface public void print(String html) { ui.post(() -> printHtml(html)); }
    }
}
