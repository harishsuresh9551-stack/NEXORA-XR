package com.harishsaikrishnan.nexora.mediapipe;

import android.content.Context;
import android.graphics.Bitmap;
import android.util.Log;

import com.google.mediapipe.framework.image.BitmapImageBuilder;
import com.google.mediapipe.framework.image.MPImage;
import com.google.mediapipe.tasks.components.containers.Category;
import com.google.mediapipe.tasks.components.containers.NormalizedLandmark;
import com.google.mediapipe.tasks.core.BaseOptions;
import com.google.mediapipe.tasks.core.Delegate;
import com.google.mediapipe.tasks.vision.core.RunningMode;
import com.google.mediapipe.tasks.vision.handlandmarker.HandLandmarker;
import com.google.mediapipe.tasks.vision.handlandmarker.HandLandmarkerResult;

import java.io.File;
import java.io.FileInputStream;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.nio.channels.FileChannel;
import java.util.List;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.atomic.AtomicBoolean;

/**
 * Android native MediaPipe Hand Landmarker bridge for NEXORA XR.
 * Runs asynchronously on a single dedicated worker thread over AR Foundation CPU frames
 * without opening a conflicting Camera2 device, detecting up to 2 hands (21 landmarks each).
 */
public final class NexoraHandLandmarkerBridge {
    private static final String TAG = "NexoraMediaPipe";
    private static final int PACKED_SIZE = 134; // [handCount, inferMs, seqId, totalFrames] + 2 * [handedness, conf, 21*3]

    private final Object _lock = new Object();
    private final float[] _packedResult = new float[PACKED_SIZE];
    private final AtomicBoolean _workerBusy = new AtomicBoolean(false);
    private ExecutorService _executor;

    private HandLandmarker _landmarker;
    private volatile boolean _initialized = false;
    private volatile String _lastError = "";

    private Bitmap _reusableBitmap;
    private ByteBuffer _pixelBuffer;
    private byte[] _scratchRgba;
    private int _bufWidth;
    private int _bufHeight;

    private long _lastTimestampMs = -1L;
    private int _sequenceId = 0;
    private int _framesProcessed = 0;

    public synchronized boolean initialize(Context context, String modelPathOrAsset, float minConfidence, int maxHands) {
        close();
        if (context == null) {
            _lastError = "Android Context is null.";
            return false;
        }

        try {
            BaseOptions.Builder baseBuilder = BaseOptions.builder().setDelegate(Delegate.CPU);
            File modelFile = new File(modelPathOrAsset);
            if (modelFile.exists() && modelFile.isFile()) {
                try (FileInputStream fis = new FileInputStream(modelFile);
                     FileChannel ch = fis.getChannel()) {
                    int size = (int) ch.size();
                    ByteBuffer directModel = ByteBuffer.allocateDirect(size).order(ByteOrder.nativeOrder());
                    ch.read(directModel);
                    directModel.rewind();
                    baseBuilder.setModelAssetBuffer(directModel);
                }
            } else {
                baseBuilder.setModelAssetPath(modelPathOrAsset);
            }

            float clampedConf = Math.max(0.20f, Math.min(0.95f, minConfidence));
            int hands = Math.max(1, Math.min(2, maxHands));

            HandLandmarker.HandLandmarkerOptions options = HandLandmarker.HandLandmarkerOptions.builder()
                    .setBaseOptions(baseBuilder.build())
                    .setRunningMode(RunningMode.VIDEO)
                    .setNumHands(hands)
                    .setMinHandDetectionConfidence(clampedConf)
                    .setMinHandPresenceConfidence(clampedConf)
                    .setMinTrackingConfidence(clampedConf)
                    .build();

            _landmarker = HandLandmarker.createFromOptions(context.getApplicationContext(), options);
            _executor = Executors.newSingleThreadExecutor(r -> {
                Thread t = new Thread(r, "NexoraMediaPipeWorker");
                t.setPriority(Thread.NORM_PRIORITY);
                return t;
            });
            _initialized = true;
            _lastError = "";
            Log.i(TAG, "MediaPipe HandLandmarker initialized (numHands=" + hands + ", conf=" + clampedConf + ")");
            return true;
        } catch (Throwable t) {
            _lastError = t.getClass().getSimpleName() + ": " + t.getMessage();
            Log.e(TAG, "Failed initializing MediaPipe HandLandmarker: " + _lastError, t);
            close();
            return false;
        }
    }

    public boolean isInitialized() {
        return _initialized && _landmarker != null;
    }

    public String getLastError() {
        return _lastError != null ? _lastError : "";
    }

    public boolean submitRgbaFrame(final byte[] rgbaBytes, final int width, final int height, final long timestampMs) {
        if (!_initialized || _landmarker == null || _executor == null || rgbaBytes == null) {
            return false;
        }
        int expectedBytes = width * height * 4;
        if (width <= 0 || height <= 0 || rgbaBytes.length < expectedBytes) {
            return false;
        }
        if (!_workerBusy.compareAndSet(false, true)) {
            return false; // Backpressure: skip frame if previous inference still running
        }

        try {
            if (_scratchRgba == null || _scratchRgba.length < expectedBytes) {
                _scratchRgba = new byte[expectedBytes];
            }
            System.arraycopy(rgbaBytes, 0, _scratchRgba, 0, expectedBytes);

            final long monoTs;
            if (timestampMs <= _lastTimestampMs) {
                monoTs = _lastTimestampMs + 1L;
            } else {
                monoTs = timestampMs;
            }
            _lastTimestampMs = monoTs;

            _executor.execute(() -> runInference(width, height, expectedBytes, monoTs));
            return true;
        } catch (Throwable t) {
            _workerBusy.set(false);
            _lastError = t.getMessage();
            return false;
        }
    }

    private void runInference(int width, int height, int expectedBytes, long timestampMs) {
        try {
            if (!_initialized || _landmarker == null) return;

            if (_reusableBitmap == null || _reusableBitmap.isRecycled() || _bufWidth != width || _bufHeight != height) {
                if (_reusableBitmap != null && !_reusableBitmap.isRecycled()) {
                    _reusableBitmap.recycle();
                }
                _reusableBitmap = Bitmap.createBitmap(width, height, Bitmap.Config.ARGB_8888);
                _bufWidth = width;
                _bufHeight = height;
            }
            if (_pixelBuffer == null || _pixelBuffer.capacity() < expectedBytes) {
                _pixelBuffer = ByteBuffer.allocateDirect(expectedBytes).order(ByteOrder.nativeOrder());
            }

            _pixelBuffer.clear();
            _pixelBuffer.put(_scratchRgba, 0, expectedBytes);
            _pixelBuffer.rewind();
            _reusableBitmap.copyPixelsFromBuffer(_pixelBuffer);

            MPImage mpImage = new BitmapImageBuilder(_reusableBitmap).build();
            long t0 = System.nanoTime();
            HandLandmarkerResult result = _landmarker.detectForVideo(mpImage, timestampMs);
            float inferMs = (System.nanoTime() - t0) / 1_000_000f;
            mpImage.close();

            synchronized (_lock) {
                java.util.Arrays.fill(_packedResult, 0f);
                _sequenceId++;
                _framesProcessed++;

                int handCount = (result != null && result.landmarks() != null)
                        ? Math.min(2, result.landmarks().size())
                        : 0;

                _packedResult[0] = handCount;
                _packedResult[1] = inferMs;
                _packedResult[2] = _sequenceId;
                _packedResult[3] = _framesProcessed;

                List<List<Category>> handednessLists = result != null ? result.handedness() : null;
                List<List<NormalizedLandmark>> allLandmarks = result != null ? result.landmarks() : null;

                for (int h = 0; h < handCount; h++) {
                    int baseOff = 4 + h * 65;
                    int handCode = 0;
                    float conf = 0.85f;

                    if (handednessLists != null && h < handednessLists.size() && !handednessLists.get(h).isEmpty()) {
                        Category cat = handednessLists.get(h).get(0);
                        String label = cat.categoryName();
                        conf = cat.score();
                        if ("Left".equalsIgnoreCase(label)) handCode = 1;
                        else if ("Right".equalsIgnoreCase(label)) handCode = 2;
                    }

                    _packedResult[baseOff] = handCode;
                    _packedResult[baseOff + 1] = conf;

                    List<NormalizedLandmark> pts = allLandmarks.get(h);
                    int n = Math.min(21, pts.size());
                    for (int p = 0; p < n; p++) {
                        NormalizedLandmark lm = pts.get(p);
                        int pOff = baseOff + 2 + p * 3;
                        _packedResult[pOff] = lm.x();
                        _packedResult[pOff + 1] = lm.y();
                        _packedResult[pOff + 2] = lm.z();
                    }
                }
            }
        } catch (Throwable t) {
            _lastError = t.getClass().getSimpleName() + ": " + t.getMessage();
            Log.w(TAG, "Inference exception: " + _lastError);
        } finally {
            _workerBusy.set(false);
        }
    }

    public float[] getLatestPackedResult() {
        synchronized (_lock) {
            return java.util.Arrays.copyOf(_packedResult, _packedResult.length);
        }
    }

    public synchronized void close() {
        _initialized = false;
        if (_executor != null) {
            _executor.shutdownNow();
            _executor = null;
        }
        if (_landmarker != null) {
            try {
                _landmarker.close();
            } catch (Throwable ignored) {
            }
            _landmarker = null;
        }
        if (_reusableBitmap != null) {
            _reusableBitmap.recycle();
            _reusableBitmap = null;
        }
        _pixelBuffer = null;
        _scratchRgba = null;
        _workerBusy.set(false);
    }
}
