package com.harishsaikrishnan.nexora;

import android.app.Activity;
import android.app.Presentation;
import android.content.Context;
import android.graphics.Bitmap;
import android.graphics.Canvas;
import android.graphics.PixelFormat;
import android.hardware.display.DisplayManager;
import android.hardware.display.VirtualDisplay;
import android.media.Image;
import android.media.ImageReader;
import android.os.Handler;
import android.os.HandlerThread;
import android.os.Looper;
import android.os.SystemClock;
import android.util.Log;
import android.view.InputDevice;
import android.view.KeyEvent;
import android.view.MotionEvent;
import android.view.View;
import android.view.ViewGroup;
import android.view.Window;
import android.view.WindowManager;
import android.view.inputmethod.BaseInputConnection;
import android.webkit.WebChromeClient;
import android.webkit.WebResourceRequest;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.FrameLayout;

import java.nio.ByteBuffer;
import java.util.Map;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.atomic.AtomicInteger;

/**
 * Renders live Android Chromium WebViews into offscreen RGBA byte buffers so Unity stereoscopic
 * VR eye cameras can composite real interactive web pages & YouTube inside 3D spatial windows.
 * Uses VirtualDisplay + Presentation + ImageReader primary, with automatic offscreen Canvas fallback.
 */
public final class NexoraOffscreenWebViewPlugin {
    private static final String TAG = "NexoraWebView";
    private static final Handler MAIN_HANDLER = new Handler(Looper.getMainLooper());
    private static final AtomicInteger NEXT_ID = new AtomicInteger(1);
    private static final Map<Integer, WebInstance> INSTANCES = new ConcurrentHashMap<>();

    private NexoraOffscreenWebViewPlugin() {}

    private static final class WebInstance {
        final int id;
        final int width;
        final int height;
        final Object frameLock = new Object();

        WebView webView;
        VirtualDisplay virtualDisplay;
        Presentation presentation;
        ImageReader imageReader;
        HandlerThread readerThread;
        Handler readerHandler;

        byte[] bufferA;
        byte[] bufferB;
        byte[] latestFrame;
        boolean frontIsA;
        volatile boolean hasNewFrame;
        volatile boolean destroyed;
        volatile int vdFramesReceived;
        volatile boolean fallbackCanvasActive;

        Bitmap fallbackBitmap;
        Canvas fallbackCanvas;
        byte[] fallbackBytes;

        volatile String currentUrl = "about:blank";
        volatile String currentTitle = "New Tab";
        volatile boolean canGoBack;
        volatile boolean canGoForward;
        volatile boolean isLoading;
        volatile long downTimeMs;

        WebInstance(int id, int width, int height) {
            this.id = id;
            this.width = width;
            this.height = height;
            int byteLen = width * height * 4;
            this.bufferA = new byte[byteLen];
            this.bufferB = new byte[byteLen];
        }
    }

    public static int createWebView(final Activity activity, final int width, final int height, final String initialUrl) {
        if (activity == null) return 0;
        final int w = Math.max(256, Math.min(1280, width));
        final int h = Math.max(256, Math.min(720, height));
        final int id = NEXT_ID.getAndIncrement();
        final WebInstance inst = new WebInstance(id, w, h);
        INSTANCES.put(id, inst);

        MAIN_HANDLER.post(() -> {
            if (inst.destroyed) return;
            try {
                inst.readerThread = new HandlerThread("NexoraWebReader_" + id);
                inst.readerThread.start();
                inst.readerHandler = new Handler(inst.readerThread.getLooper());

                WebView wv = new WebView(activity);
                configureWebView(wv, inst);
                inst.webView = wv;

                boolean vdOk = setupVirtualDisplay(activity, inst, wv);
                if (!vdOk) {
                    enableCanvasFallback(inst);
                } else {
                    // Schedule health check: if GPU VirtualDisplay outputs 0 frames after 2.6s, fallback cleanly
                    MAIN_HANDLER.postDelayed(() -> {
                        if (!inst.destroyed && inst.vdFramesReceived == 0 && !inst.fallbackCanvasActive) {
                            Log.w(TAG, "VirtualDisplay yielded 0 frames for id=" + id + "; switching to offscreen Canvas draw.");
                            enableCanvasFallback(inst);
                        }
                    }, 2600L);
                }

                if (initialUrl != null && !initialUrl.isEmpty()) {
                    inst.currentUrl = initialUrl;
                    wv.loadUrl(initialUrl);
                }
            } catch (Throwable t) {
                Log.e(TAG, "Failed creating offscreen WebView id=" + id, t);
                enableCanvasFallback(inst);
            }
        });
        return id;
    }

    private static void configureWebView(WebView wv, WebInstance inst) {
        wv.setInitialScale(100);
        wv.setFocusable(true);
        wv.setFocusableInTouchMode(true);
        wv.setBackgroundColor(0xFF0B111E);

        WebSettings s = wv.getSettings();
        s.setJavaScriptEnabled(true);
        s.setDomStorageEnabled(true);
        s.setDatabaseEnabled(true);
        s.setMediaPlaybackRequiresUserGesture(false);
        s.setUseWideViewPort(true);
        s.setLoadWithOverviewMode(true);
        s.setBuiltInZoomControls(true);
        s.setDisplayZoomControls(false);
        s.setMixedContentMode(WebSettings.MIXED_CONTENT_COMPATIBILITY_MODE);
        s.setUserAgentString(
            "Mozilla/5.0 (Linux; Android 14; Mobile) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Mobile Safari/537.36"
        );

        wv.setWebViewClient(new WebViewClient() {
            @Override
            public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
                String u = request != null && request.getUrl() != null ? request.getUrl().toString() : "";
                if (u.startsWith("http://") || u.startsWith("https://")) {
                    return false;
                }
                return true; // keep navigation strictly inside spatial WebView
            }

            @Override
            public void onPageStarted(WebView view, String url, Bitmap favicon) {
                inst.isLoading = true;
                if (url != null) inst.currentUrl = url;
                inst.canGoBack = view.canGoBack();
                inst.canGoForward = view.canGoForward();
            }

            @Override
            public void onPageFinished(WebView view, String url) {
                inst.isLoading = false;
                if (url != null) inst.currentUrl = url;
                String title = view.getTitle();
                if (title != null && !title.isEmpty()) inst.currentTitle = title;
                inst.canGoBack = view.canGoBack();
                inst.canGoForward = view.canGoForward();
                if (inst.fallbackCanvasActive) {
                    captureCanvasFrame(inst);
                }
            }
        });

        wv.setWebChromeClient(new WebChromeClient() {
            @Override
            public void onReceivedTitle(WebView view, String title) {
                if (title != null && !title.isEmpty()) inst.currentTitle = title;
            }
        });

        wv.measure(
            View.MeasureSpec.makeMeasureSpec(inst.width, View.MeasureSpec.EXACTLY),
            View.MeasureSpec.makeMeasureSpec(inst.height, View.MeasureSpec.EXACTLY)
        );
        wv.layout(0, 0, inst.width, inst.height);
        wv.onResume();
        wv.resumeTimers();
    }

    private static boolean setupVirtualDisplay(Activity activity, WebInstance inst, WebView wv) {
        try {
            DisplayManager dm = (DisplayManager) activity.getSystemService(Context.DISPLAY_SERVICE);
            if (dm == null) return false;

            inst.imageReader = ImageReader.newInstance(inst.width, inst.height, PixelFormat.RGBA_8888, 2);
            inst.imageReader.setOnImageAvailableListener(reader -> {
                if (inst.destroyed || inst.fallbackCanvasActive) return;
                Image image = null;
                try {
                    image = reader.acquireLatestImage();
                    if (image == null) return;
                    Image.Plane[] planes = image.getPlanes();
                    if (planes == null || planes.length == 0) return;

                    ByteBuffer buf = planes[0].getBuffer();
                    int rowStride = planes[0].getRowStride();
                    int pixelStride = planes[0].getPixelStride();
                    byte[] target = inst.frontIsA ? inst.bufferB : inst.bufferA;

                    if (pixelStride == 4 && rowStride == inst.width * 4) {
                        buf.position(0);
                        buf.get(target, 0, Math.min(target.length, buf.remaining()));
                    } else if (pixelStride == 4) {
                        int rowBytes = inst.width * 4;
                        for (int y = 0; y < inst.height; y++) {
                            buf.position(y * rowStride);
                            buf.get(target, y * rowBytes, rowBytes);
                        }
                    }

                    synchronized (inst.frameLock) {
                        inst.latestFrame = target;
                        inst.frontIsA = !inst.frontIsA;
                        inst.hasNewFrame = true;
                        inst.vdFramesReceived++;
                    }
                } catch (Throwable ignored) {
                } finally {
                    if (image != null) {
                        try { image.close(); } catch (Throwable ignored) {}
                    }
                }
            }, inst.readerHandler);

            inst.virtualDisplay = dm.createVirtualDisplay(
                "NexoraWebVD_" + inst.id,
                inst.width,
                inst.height,
                160,
                inst.imageReader.getSurface(),
                DisplayManager.VIRTUAL_DISPLAY_FLAG_OWN_CONTENT_ONLY
            );
            if (inst.virtualDisplay == null) return false;

            inst.presentation = new Presentation(activity, inst.virtualDisplay.getDisplay());
            Window win = inst.presentation.getWindow();
            if (win != null) {
                win.addFlags(
                    WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE |
                    WindowManager.LayoutParams.FLAG_HARDWARE_ACCELERATED
                );
            }
            FrameLayout container = new FrameLayout(inst.presentation.getContext());
            container.addView(wv, new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT,
                ViewGroup.LayoutParams.MATCH_PARENT
            ));
            inst.presentation.setContentView(container);
            inst.presentation.show();
            Log.i(TAG, "Offscreen WebView VirtualDisplay started id=" + inst.id + " (" + inst.width + "x" + inst.height + ")");
            return true;
        } catch (Throwable t) {
            Log.w(TAG, "VirtualDisplay setup failed for id=" + inst.id + ": " + t.getMessage());
            return false;
        }
    }

    private static void enableCanvasFallback(WebInstance inst) {
        if (inst.destroyed || inst.fallbackCanvasActive) return;
        inst.fallbackCanvasActive = true;
        MAIN_HANDLER.post(() -> {
            if (inst.destroyed || inst.webView == null) return;
            try {
                if (inst.presentation != null) {
                    if (inst.webView.getParent() instanceof ViewGroup) {
                        ((ViewGroup) inst.webView.getParent()).removeView(inst.webView);
                    }
                    inst.presentation.dismiss();
                    inst.presentation = null;
                }
                if (inst.virtualDisplay != null) {
                    inst.virtualDisplay.release();
                    inst.virtualDisplay = null;
                }
                inst.webView.measure(
                    View.MeasureSpec.makeMeasureSpec(inst.width, View.MeasureSpec.EXACTLY),
                    View.MeasureSpec.makeMeasureSpec(inst.height, View.MeasureSpec.EXACTLY)
                );
                inst.webView.layout(0, 0, inst.width, inst.height);
            } catch (Throwable ignored) {}
            scheduleCanvasPump(inst);
        });
    }

    private static void scheduleCanvasPump(WebInstance inst) {
        if (inst.destroyed || !inst.fallbackCanvasActive) return;
        captureCanvasFrame(inst);
        MAIN_HANDLER.postDelayed(() -> scheduleCanvasPump(inst), 66L);
    }

    private static void captureCanvasFrame(WebInstance inst) {
        if (inst.destroyed || inst.webView == null) return;
        try {
            if (inst.fallbackBitmap == null) {
                inst.fallbackBitmap = Bitmap.createBitmap(inst.width, inst.height, Bitmap.Config.ARGB_8888);
                inst.fallbackCanvas = new Canvas(inst.fallbackBitmap);
                inst.fallbackBytes = new byte[inst.width * inst.height * 4];
            }
            inst.webView.draw(inst.fallbackCanvas);
            ByteBuffer bb = ByteBuffer.wrap(inst.fallbackBytes);
            inst.fallbackBitmap.copyPixelsToBuffer(bb);

            synchronized (inst.frameLock) {
                byte[] target = inst.frontIsA ? inst.bufferB : inst.bufferA;
                System.arraycopy(inst.fallbackBytes, 0, target, 0, target.length);
                inst.latestFrame = target;
                inst.frontIsA = !inst.frontIsA;
                inst.hasNewFrame = true;
            }
        } catch (Throwable ignored) {}
    }

    public static boolean hasNewFrame(int id) {
        WebInstance inst = INSTANCES.get(id);
        return inst != null && inst.hasNewFrame;
    }

    public static byte[] consumeLatestFrame(int id) {
        WebInstance inst = INSTANCES.get(id);
        if (inst == null || !inst.hasNewFrame) return null;
        synchronized (inst.frameLock) {
            if (!inst.hasNewFrame || inst.latestFrame == null) return null;
            inst.hasNewFrame = false;
            return inst.latestFrame;
        }
    }

    public static void loadUrl(int id, final String url) {
        WebInstance inst = INSTANCES.get(id);
        if (inst == null || url == null) return;
        MAIN_HANDLER.post(() -> {
            if (!inst.destroyed && inst.webView != null) {
                inst.isLoading = true;
                inst.currentUrl = url;
                inst.webView.loadUrl(url);
            }
        });
    }

    public static void goBack(int id) {
        WebInstance inst = INSTANCES.get(id);
        if (inst == null) return;
        MAIN_HANDLER.post(() -> {
            if (!inst.destroyed && inst.webView != null && inst.webView.canGoBack()) {
                inst.webView.goBack();
            }
        });
    }

    public static void goForward(int id) {
        WebInstance inst = INSTANCES.get(id);
        if (inst == null) return;
        MAIN_HANDLER.post(() -> {
            if (!inst.destroyed && inst.webView != null && inst.webView.canGoForward()) {
                inst.webView.goForward();
            }
        });
    }

    public static void reload(int id) {
        WebInstance inst = INSTANCES.get(id);
        if (inst == null) return;
        MAIN_HANDLER.post(() -> {
            if (!inst.destroyed && inst.webView != null) {
                inst.webView.reload();
            }
        });
    }

    public static void evaluateJavascript(int id, final String js) {
        WebInstance inst = INSTANCES.get(id);
        if (inst == null || js == null) return;
        MAIN_HANDLER.post(() -> {
            if (!inst.destroyed && inst.webView != null) {
                inst.webView.evaluateJavascript(js, null);
            }
        });
    }

    public static void dispatchTouch(int id, final int action, final float xPx, final float yPx) {
        WebInstance inst = INSTANCES.get(id);
        if (inst == null) return;
        MAIN_HANDLER.post(() -> {
            if (inst.destroyed || inst.webView == null) return;
            long now = SystemClock.uptimeMillis();
            if (action == MotionEvent.ACTION_DOWN) {
                inst.downTimeMs = now;
                inst.webView.requestFocus();
            }
            MotionEvent ev = MotionEvent.obtain(inst.downTimeMs, now, action, xPx, yPx, 0);
            ev.setSource(InputDevice.SOURCE_TOUCHSCREEN);
            inst.webView.dispatchTouchEvent(ev);
            ev.recycle();
        });
    }

    public static void dispatchScroll(int id, final float xPx, final float yPx, final float deltaX, final float deltaY) {
        WebInstance inst = INSTANCES.get(id);
        if (inst == null) return;
        MAIN_HANDLER.post(() -> {
            if (inst.destroyed || inst.webView == null) return;
            long now = SystemClock.uptimeMillis();
            MotionEvent.PointerProperties[] props = new MotionEvent.PointerProperties[1];
            props[0] = new MotionEvent.PointerProperties();
            props[0].id = 0;
            props[0].toolType = MotionEvent.TOOL_TYPE_MOUSE;

            MotionEvent.PointerCoords[] coords = new MotionEvent.PointerCoords[1];
            coords[0] = new MotionEvent.PointerCoords();
            coords[0].x = xPx;
            coords[0].y = yPx;
            coords[0].setAxisValue(MotionEvent.AXIS_VSCROLL, deltaY);
            coords[0].setAxisValue(MotionEvent.AXIS_HSCROLL, deltaX);

            MotionEvent ev = MotionEvent.obtain(
                now, now, MotionEvent.ACTION_SCROLL, 1, props, coords,
                0, 0, 1f, 1f, 0, 0, InputDevice.SOURCE_CLASS_POINTER, 0
            );
            inst.webView.dispatchGenericMotionEvent(ev);
            ev.recycle();
        });
    }

    public static void injectText(int id, final String text) {
        WebInstance inst = INSTANCES.get(id);
        if (inst == null || text == null || text.isEmpty()) return;
        MAIN_HANDLER.post(() -> {
            if (inst.destroyed || inst.webView == null) return;
            BaseInputConnection ic = new BaseInputConnection(inst.webView, true);
            ic.commitText(text, 1);
        });
    }

    public static void injectKeyCode(int id, final int keyCode) {
        WebInstance inst = INSTANCES.get(id);
        if (inst == null) return;
        MAIN_HANDLER.post(() -> {
            if (inst.destroyed || inst.webView == null) return;
            inst.webView.dispatchKeyEvent(new KeyEvent(KeyEvent.ACTION_DOWN, keyCode));
            inst.webView.dispatchKeyEvent(new KeyEvent(KeyEvent.ACTION_UP, keyCode));
        });
    }

    public static String getCurrentUrl(int id) {
        WebInstance inst = INSTANCES.get(id);
        return inst != null && inst.currentUrl != null ? inst.currentUrl : "";
    }

    public static String getCurrentTitle(int id) {
        WebInstance inst = INSTANCES.get(id);
        return inst != null && inst.currentTitle != null ? inst.currentTitle : "";
    }

    public static boolean isLoading(int id) {
        WebInstance inst = INSTANCES.get(id);
        return inst != null && inst.isLoading;
    }

    public static boolean canGoBack(int id) {
        WebInstance inst = INSTANCES.get(id);
        return inst != null && inst.canGoBack;
    }

    public static boolean canGoForward(int id) {
        WebInstance inst = INSTANCES.get(id);
        return inst != null && inst.canGoForward;
    }

    public static void destroyWebView(int id) {
        WebInstance inst = INSTANCES.remove(id);
        if (inst == null) return;
        inst.destroyed = true;
        MAIN_HANDLER.post(() -> {
            try {
                if (inst.webView != null) {
                    inst.webView.stopLoading();
                    inst.webView.loadUrl("about:blank");
                    inst.webView.destroy();
                    inst.webView = null;
                }
                if (inst.presentation != null) {
                    inst.presentation.dismiss();
                    inst.presentation = null;
                }
                if (inst.virtualDisplay != null) {
                    inst.virtualDisplay.release();
                    inst.virtualDisplay = null;
                }
                if (inst.imageReader != null) {
                    inst.imageReader.close();
                    inst.imageReader = null;
                }
                if (inst.readerThread != null) {
                    inst.readerThread.quitSafely();
                    inst.readerThread = null;
                }
                if (inst.fallbackBitmap != null) {
                    inst.fallbackBitmap.recycle();
                    inst.fallbackBitmap = null;
                }
            } catch (Throwable ignored) {}
        });
    }
}
