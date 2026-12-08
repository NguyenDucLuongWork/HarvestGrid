using System;
using System.Collections.Generic;
using UnityEngine;

namespace HarvestGrid.Managers.Auth
{
    /// <summary>
    /// Triển khai IGoogleAuthProvider cho Android thông qua Google Identity Services
    /// AuthorizationClient (không sử dụng Google Play Games Services hay Google Play Console).
    /// Nhận one-time ServerAuthCode và chuyển cho PlayFab LoginWithGoogleAccount.
    /// </summary>
    public class GoogleAndroidAuthProvider : MonoBehaviour, IGoogleAuthProvider
    {
        [Header("Google OAuth Configuration")]
        [Tooltip("Web Application OAuth 2.0 Client ID từ Google Cloud Console (*.apps.googleusercontent.com). KHÔNG nhập Client Secret vào đây.")]
        [SerializeField] private string webClientId = string.Empty;

        [Tooltip("Thời gian chờ tối đa (giây) cho luồng xác thực Google trước khi tự động hủy.")]
        [SerializeField] private float requestTimeoutSeconds = 90f;

        private const string BridgeClassName = "com.harvestgrid.auth.GoogleAuthBridge";
        private const string CallbackInterfaceName = "com.harvestgrid.auth.GoogleAuthCallback";
        private const string UnityPlayerClassName = "com.unity3d.player.UnityPlayer";

        private readonly object queueLock = new object();
        private readonly Queue<Action> mainThreadActions = new Queue<Action>();

        private bool isRequestInProgress;
        private float requestStartRealtime;
        private Action<string> pendingOnSuccess;
        private Action<AuthErrorInfo> pendingOnError;
        private bool isDestroyed;

        public bool IsConfigured =>
            !string.IsNullOrWhiteSpace(webClientId) &&
            webClientId.Trim().EndsWith(".apps.googleusercontent.com", StringComparison.OrdinalIgnoreCase);

        public void SignIn(Action<string> onServerAuthCodeSuccess, Action<AuthErrorInfo> onError)
        {
            if (isDestroyed)
            {
                onError?.Invoke(AuthErrorHandler.CreateSystemError(
                    "Google Sign-In service is not ready. Please try again.",
                    "GoogleAndroidAuthProvider has been destroyed."));
                return;
            }

            if (!IsConfigured)
            {
                var configErr = AuthErrorHandler.CreateGoogleSdkNotConfiguredError();
                AuthErrorHandler.LogError(AuthErrorHandler.ContextGoogleLogin, configErr);
                onError?.Invoke(configErr);
                return;
            }

            if (isRequestInProgress)
            {
                var busyErr = AuthErrorHandler.CreateValidationError(
                    "Google Sign-In is already in progress. Please wait.",
                    "Concurrent GoogleAndroidAuthProvider.SignIn rejected.");
                AuthErrorHandler.LogError(AuthErrorHandler.ContextGoogleLogin, busyErr);
                onError?.Invoke(busyErr);
                return;
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            StartAndroidAuthorization(onServerAuthCodeSuccess, onError);
#elif UNITY_EDITOR
            var editorErr = AuthErrorHandler.CreateGoogleEditorNotSupportedError();
            AuthErrorHandler.LogError(AuthErrorHandler.ContextGoogleLogin, editorErr);
            onError?.Invoke(editorErr);
#else
            var platformErr = AuthErrorHandler.CreateGoogleSdkNotConfiguredError();
            AuthErrorHandler.LogError(AuthErrorHandler.ContextGoogleLogin, platformErr);
            onError?.Invoke(platformErr);
#endif
        }

        public void SignOut()
        {
            ClearPendingCallbacks();

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass(UnityPlayerClassName))
                using (var currentActivity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var bridgeClass = new AndroidJavaClass(BridgeClassName))
                {
                    bridgeClass.CallStatic("signOut", currentActivity);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"{AuthErrorHandler.ContextGoogleLogin} Bỏ qua lỗi khi gọi native signOut: {ex.Message}");
            }
#endif
        }

        private void Update()
        {
            DrainMainThreadQueue();

            if (isRequestInProgress && requestTimeoutSeconds > 0f)
            {
                if (Time.realtimeSinceStartup - requestStartRealtime >= requestTimeoutSeconds)
                {
                    CancelNativeRequest();
                    var timeoutErr = AuthErrorHandler.MapGoogleAndroidError(
                        15,
                        $"Google Authorization timed out after {requestTimeoutSeconds:F0}s.");
                    CompleteWithError(timeoutErr);
                }
            }
        }

        private void OnDestroy()
        {
            isDestroyed = true;
            if (isRequestInProgress)
            {
                CancelNativeRequest();
            }
            ClearPendingCallbacks();
            lock (queueLock)
            {
                mainThreadActions.Clear();
            }
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private void StartAndroidAuthorization(Action<string> onSuccess, Action<AuthErrorInfo> onError)
        {
            isRequestInProgress = true;
            requestStartRealtime = Time.realtimeSinceStartup;
            pendingOnSuccess = onSuccess;
            pendingOnError = onError;

            try
            {
                using (var unityPlayer = new AndroidJavaClass(UnityPlayerClassName))
                using (var currentActivity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var bridgeClass = new AndroidJavaClass(BridgeClassName))
                {
                    if (currentActivity == null)
                    {
                        CompleteWithError(AuthErrorHandler.CreateSystemError(
                            "Unable to launch Google Sign-In on this device.",
                            "UnityPlayer.currentActivity is null."));
                        return;
                    }

                    var callbackProxy = new GoogleAuthCallbackProxy(this);
                    Debug.Log($"{AuthErrorHandler.ContextGoogleLogin} Khởi chạy Google Identity Services AuthorizationClient trên Android...");
                    bridgeClass.CallStatic("signIn", currentActivity, webClientId.Trim(), callbackProxy);
                }
            }
            catch (Exception ex)
            {
                var mapped = AuthErrorHandler.MapException(ex, AuthErrorHandler.ContextGoogleLogin);
                CompleteWithError(mapped);
            }
        }
#endif

        private void CancelNativeRequest()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var bridgeClass = new AndroidJavaClass(BridgeClassName))
                {
                    bridgeClass.CallStatic("cancelActiveRequest");
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"{AuthErrorHandler.ContextGoogleLogin} Không thể hủy native request: {ex.Message}");
            }
#endif
        }

        private void EnqueueMainThread(Action action)
        {
            if (action == null || isDestroyed)
                return;

            lock (queueLock)
            {
                mainThreadActions.Enqueue(action);
            }
        }

        private void DrainMainThreadQueue()
        {
            while (true)
            {
                Action nextAction = null;
                lock (queueLock)
                {
                    if (mainThreadActions.Count > 0)
                    {
                        nextAction = mainThreadActions.Dequeue();
                    }
                }

                if (nextAction == null)
                    break;

                try
                {
                    nextAction.Invoke();
                }
                catch (Exception ex)
                {
                    Debug.LogException(ex);
                }
            }
        }

        private void CompleteWithSuccess(string serverAuthCode)
        {
            if (!isRequestInProgress)
                return;

            var successCallback = pendingOnSuccess;
            var errorCallback = pendingOnError;
            ClearPendingCallbacks();

            if (string.IsNullOrWhiteSpace(serverAuthCode))
            {
                var emptyErr = AuthErrorHandler.CreateGoogleAccountError(
                    "Android Google Authorization returned empty ServerAuthCode.");
                errorCallback?.Invoke(emptyErr);
                return;
            }

            // Bảo mật: không bao giờ ghi log serverAuthCode hay lưu vào PlayerPrefs.
            successCallback?.Invoke(serverAuthCode);
        }

        private void CompleteWithError(AuthErrorInfo errorInfo)
        {
            if (!isRequestInProgress)
                return;

            var errorCallback = pendingOnError;
            ClearPendingCallbacks();

            errorCallback?.Invoke(errorInfo ?? AuthErrorHandler.CreateGoogleAccountError("Unknown Android Google Auth error."));
        }

        private void ClearPendingCallbacks()
        {
            isRequestInProgress = false;
            pendingOnSuccess = null;
            pendingOnError = null;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private sealed class GoogleAuthCallbackProxy : AndroidJavaProxy
        {
            private readonly GoogleAndroidAuthProvider owner;

            public GoogleAuthCallbackProxy(GoogleAndroidAuthProvider owner)
                : base(CallbackInterfaceName)
            {
                this.owner = owner;
            }

            // Được gọi từ Java (com.harvestgrid.auth.GoogleAuthCallback)
            public void onSuccess(string serverAuthCode)
            {
                if (owner == null) return;
                owner.EnqueueMainThread(() => owner.CompleteWithSuccess(serverAuthCode));
            }

            public void onCancelled()
            {
                if (owner == null) return;
                owner.EnqueueMainThread(() =>
                    owner.CompleteWithError(AuthErrorHandler.CreateGoogleCancelledError()));
            }

            public void onError(int errorCode, string errorMessage)
            {
                if (owner == null) return;
                owner.EnqueueMainThread(() =>
                    owner.CompleteWithError(AuthErrorHandler.MapGoogleAndroidError(errorCode, errorMessage)));
            }
        }
#endif
    }
}

