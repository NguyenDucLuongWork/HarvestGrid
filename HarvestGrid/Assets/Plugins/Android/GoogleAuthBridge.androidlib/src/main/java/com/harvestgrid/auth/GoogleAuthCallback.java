package com.harvestgrid.auth;

/**
 * Callback interface invoked from Android native Google Authorization flow
 * and implemented in Unity via AndroidJavaProxy.
 */
public interface GoogleAuthCallback {
    void onSuccess(String serverAuthCode);
    void onCancelled();
    void onError(int errorCode, String errorMessage);
}

