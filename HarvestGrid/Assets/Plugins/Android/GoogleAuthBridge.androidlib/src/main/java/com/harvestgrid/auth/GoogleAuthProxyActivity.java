package com.harvestgrid.auth;

import android.app.Activity;
import android.app.PendingIntent;
import android.content.Intent;
import android.content.IntentSender;
import android.os.Bundle;
import android.util.Log;

import com.google.android.gms.auth.api.identity.AuthorizationRequest;
import com.google.android.gms.auth.api.identity.AuthorizationResult;
import com.google.android.gms.auth.api.identity.Identity;
import com.google.android.gms.common.api.ApiException;
import com.google.android.gms.common.api.CommonStatusCodes;
import com.google.android.gms.common.api.Scope;

import java.util.Arrays;
import java.util.List;

/**
 * Transparent helper Activity that runs Google Identity Services AuthorizationClient
 * and delivers a one-time ServerAuthCode back to GoogleAuthBridge.
 */
public class GoogleAuthProxyActivity extends Activity {
    private static final String TAG = "HG_GoogleAuthProxy";

    static final String EXTRA_WEB_CLIENT_ID = "com.harvestgrid.auth.EXTRA_WEB_CLIENT_ID";
    private static final String STATE_AUTH_STARTED = "hg_auth_started";
    private static final int REQUEST_CODE_AUTHORIZE = 9101;
    private static final int STATUS_SIGN_IN_CANCELLED = 12501;

    private boolean authStarted;
    private boolean resultDelivered;

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);

        if (savedInstanceState != null) {
            authStarted = savedInstanceState.getBoolean(STATE_AUTH_STARTED, false);
        }

        if (!authStarted) {
            authStarted = true;
            startAuthorizationFlow();
        }
    }

    @Override
    protected void onSaveInstanceState(Bundle outState) {
        super.onSaveInstanceState(outState);
        outState.putBoolean(STATE_AUTH_STARTED, authStarted);
    }

    private void startAuthorizationFlow() {
        Intent intent = getIntent();
        String webClientId = intent != null ? intent.getStringExtra(EXTRA_WEB_CLIENT_ID) : null;
        if (webClientId == null || webClientId.trim().isEmpty()) {
            deliverErrorAndFinish(GoogleAuthBridge.ERROR_INVALID_ARGUMENT, "Missing Web OAuth Client ID.");
            return;
        }

        try {
            List<Scope> requestedScopes = Arrays.asList(
                new Scope("openid"),
                new Scope("email"),
                new Scope("profile")
            );

            AuthorizationRequest authorizationRequest = AuthorizationRequest.builder()
                .setRequestedScopes(requestedScopes)
                .requestOfflineAccess(webClientId.trim())
                .build();

            Identity.getAuthorizationClient(this)
                .authorize(authorizationRequest)
                .addOnSuccessListener(this, authorizationResult -> {
                    if (isFinishing() || isDestroyed()) {
                        return;
                    }

                    if (authorizationResult == null) {
                        deliverErrorAndFinish(GoogleAuthBridge.ERROR_EMPTY_AUTH_CODE, "AuthorizationResult is null.");
                        return;
                    }

                    if (authorizationResult.hasResolution()) {
                        PendingIntent pendingIntent = authorizationResult.getPendingIntent();
                        if (pendingIntent == null) {
                            deliverErrorAndFinish(GoogleAuthBridge.ERROR_RESOLUTION_FAILED, "Resolution PendingIntent is null.");
                            return;
                        }

                        try {
                            startIntentSenderForResult(
                                pendingIntent.getIntentSender(),
                                REQUEST_CODE_AUTHORIZE,
                                null,
                                0,
                                0,
                                0,
                                null
                            );
                        } catch (IntentSender.SendIntentException ex) {
                            Log.e(TAG, "Failed to start Google authorization resolution UI.", ex);
                            deliverErrorAndFinish(GoogleAuthBridge.ERROR_RESOLUTION_FAILED, "Unable to open Google consent screen.");
                        }
                    } else {
                        handleAuthorizationResult(authorizationResult);
                    }
                })
                .addOnFailureListener(this, ex -> {
                    if (isFinishing() || isDestroyed()) {
                        return;
                    }
                    handleAuthorizationException(ex);
                });
        } catch (Exception ex) {
            Log.e(TAG, "Unexpected exception starting Google AuthorizationClient.", ex);
            deliverErrorAndFinish(GoogleAuthBridge.ERROR_LAUNCH_FAILED, ex.getMessage());
        }
    }

    @Override
    protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);

        if (requestCode != REQUEST_CODE_AUTHORIZE) {
            return;
        }

        if (resultCode == Activity.RESULT_CANCELED) {
            deliverCancelledAndFinish();
            return;
        }

        try {
            AuthorizationResult authorizationResult = Identity.getAuthorizationClient(this)
                .getAuthorizationResultFromIntent(data);
            handleAuthorizationResult(authorizationResult);
        } catch (ApiException ex) {
            handleAuthorizationException(ex);
        } catch (Exception ex) {
            Log.e(TAG, "Unexpected error parsing Google authorization intent result.", ex);
            deliverErrorAndFinish(GoogleAuthBridge.ERROR_RESOLUTION_FAILED, ex.getMessage());
        }
    }

    private void handleAuthorizationResult(AuthorizationResult result) {
        if (result == null) {
            deliverErrorAndFinish(GoogleAuthBridge.ERROR_EMPTY_AUTH_CODE, "Google authorization returned null result.");
            return;
        }

        String serverAuthCode = result.getServerAuthCode();
        if (serverAuthCode == null || serverAuthCode.trim().isEmpty()) {
            deliverErrorAndFinish(
                GoogleAuthBridge.ERROR_EMPTY_AUTH_CODE,
                "Google authorization completed without ServerAuthCode. Verify Web OAuth Client ID."
            );
            return;
        }

        resultDelivered = true;
        GoogleAuthBridge.deliverSuccess(serverAuthCode);
        finishSafely();
    }

    private void handleAuthorizationException(Exception ex) {
        if (ex instanceof ApiException) {
            ApiException apiEx = (ApiException) ex;
            int statusCode = apiEx.getStatusCode();
            if (statusCode == CommonStatusCodes.CANCELED || statusCode == STATUS_SIGN_IN_CANCELLED) {
                deliverCancelledAndFinish();
                return;
            }
            deliverErrorAndFinish(statusCode, "Google Play Services ApiException (StatusCode=" + statusCode + ").");
            return;
        }

        deliverErrorAndFinish(GoogleAuthBridge.ERROR_RESOLUTION_FAILED, ex != null ? ex.getMessage() : "Unknown Google authorization error.");
    }

    private void deliverCancelledAndFinish() {
        if (resultDelivered) {
            finishSafely();
            return;
        }
        resultDelivered = true;
        GoogleAuthBridge.deliverCancelled();
        finishSafely();
    }

    private void deliverErrorAndFinish(int errorCode, String errorMessage) {
        if (resultDelivered) {
            finishSafely();
            return;
        }
        resultDelivered = true;
        GoogleAuthBridge.deliverError(errorCode, errorMessage);
        finishSafely();
    }

    private void finishSafely() {
        if (!isFinishing()) {
            finish();
            overridePendingTransition(0, 0);
        }
    }

    @Override
    protected void onDestroy() {
        if (isFinishing() && !resultDelivered) {
            resultDelivered = true;
            GoogleAuthBridge.deliverCancelled();
        }
        super.onDestroy();
    }
}

