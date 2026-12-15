package com.harvestgrid.auth;

import android.app.Activity;
import android.content.Intent;
import android.util.Log;

/**
 * Thread-safe bridge entry point called from Unity C# (GoogleAndroidAuthProvider)
 * to start Google Identity Services AuthorizationClient flow without Play Games Services.
 */
public final class GoogleAuthBridge {
    private static final String TAG = "HG_GoogleAuthBridge";

    public static final int ERROR_INVALID_ARGUMENT = -1001;
    public static final int ERROR_ALREADY_IN_PROGRESS = -1002;
    public static final int ERROR_LAUNCH_FAILED = -1003;
    public static final int ERROR_EMPTY_AUTH_CODE = -1004;
    public static final int ERROR_RESOLUTION_FAILED = -1005;

    private static final Object LOCK = new Object();
    private static GoogleAuthCallback activeCallback;
    private static boolean isInProgress;

    private GoogleAuthBridge() {
    }

    /**
     * Launches GoogleAuthProxyActivity to obtain an OAuth 2.0 Server Auth Code
     * for PlayFab LoginWithGoogleAccount.
     */
    public static void signIn(Activity unityActivity, String webClientId, GoogleAuthCallback callback) {
        if (callback == null) {
            Log.e(TAG, "signIn aborted: callback is null.");
            return;
        }

        if (unityActivity == null || unityActivity.isFinishing()) {
            Log.e(TAG, "signIn aborted: unityActivity is null or finishing.");
            callback.onError(ERROR_INVALID_ARGUMENT, "Unity Android Activity is unavailable.");
            return;
        }

        if (webClientId == null || webClientId.trim().isEmpty()) {
            Log.e(TAG, "signIn aborted: webClientId is empty.");
            callback.onError(ERROR_INVALID_ARGUMENT, "Web OAuth Client ID is not configured.");
            return;
        }

        synchronized (LOCK) {
            if (isInProgress) {
                Log.w(TAG, "signIn rejected: another Google authorization request is already active.");
                callback.onError(ERROR_ALREADY_IN_PROGRESS, "Google authorization is already in progress.");
                return;
            }
            activeCallback = callback;
            isInProgress = true;
        }

        try {
            final Intent intent = new Intent(unityActivity, GoogleAuthProxyActivity.class);
            intent.putExtra(GoogleAuthProxyActivity.EXTRA_WEB_CLIENT_ID, webClientId.trim());
            unityActivity.runOnUiThread(() -> {
                try {
                    unityActivity.startActivity(intent);
                } catch (Exception ex) {
                    Log.e(TAG, "Failed to launch GoogleAuthProxyActivity.", ex);
                    deliverError(ERROR_LAUNCH_FAILED, "Unable to launch Google authorization screen.");
                }
            });
        } catch (Exception ex) {
            Log.e(TAG, "Failed to prepare GoogleAuthProxyActivity intent.", ex);
            deliverError(ERROR_LAUNCH_FAILED, "Unable to start Google authorization flow.");
        }
    }

    /**
     * Cancels any pending callback reference (e.g. on Unity timeout or scene unload).
     */
    public static void cancelActiveRequest() {
        synchronized (LOCK) {
            activeCallback = null;
            isInProgress = false;
        }
    }

    /**
     * Cleans up bridge state on sign-out. AuthorizationClient does not maintain a
     * persistent PlayFab session; Unity clears AuthSession separately.
     */
    public static void signOut(Activity unityActivity) {
        cancelActiveRequest();
        Log.i(TAG, "GoogleAuthBridge signOut cleanup completed.");
    }

    static void deliverSuccess(String serverAuthCode) {
        GoogleAuthCallback cb = consumeCallback();
        if (cb != null) {
            // Security: never log serverAuthCode or tokens.
            Log.i(TAG, "Google authorization succeeded (ServerAuthCode received).");
            cb.onSuccess(serverAuthCode);
        }
    }

    static void deliverCancelled() {
        GoogleAuthCallback cb = consumeCallback();
        if (cb != null) {
            Log.i(TAG, "Google authorization cancelled by user.");
            cb.onCancelled();
        }
    }

    static void deliverError(int errorCode, String errorMessage) {
        GoogleAuthCallback cb = consumeCallback();
        if (cb != null) {
            Log.w(TAG, "Google authorization failed. StatusCode=" + errorCode + ", Message=" + errorMessage);
            cb.onError(errorCode, errorMessage != null ? errorMessage : "Google authorization failed.");
        }
    }

    private static GoogleAuthCallback consumeCallback() {
        synchronized (LOCK) {
            GoogleAuthCallback cb = activeCallback;
            activeCallback = null;
            isInProgress = false;
            return cb;
        }
    }
}

