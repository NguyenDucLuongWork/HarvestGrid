using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using GoogleMobileAds.Api;
using System;
using UnityEngine.Events;
using LgTyLib.Core;

public class GoogleAdsManager : BaseSingleton<GoogleAdsManager>
{
    [SerializeField]
    private string bannerId;
    [SerializeField]
    private string interId;
    [SerializeField]
    private string rewardedId;

    BannerView _bannerView;
    private InterstitialAd _interstitialAd;
    private RewardedAd _rewardedAd;

    [Header("Ads Events For Game")]
    public UnityAction interRewardEvent;
    public UnityAction RewardedEndEvent;

    // Start is called before the first frame update
    void Start()
    {
        // Initialize the Google Mobile Ads SDK.
        MobileAds.RaiseAdEventsOnUnityMainThread = true;
        MobileAds.Initialize(initStatus =>
        {
            LoadBannerAd();
            LoadInterstitialAd();
            interRewardEvent += () => GiveInterReward();

            LoadRewardedAd();
            RewardedEndEvent += () => GiveRewarededReward();
        });
    }

    // Update is called once per frame
    void Update()
    {

    }

    #region Banner Ads

    public void LoadBannerAd()
    {
        // create an instance of a banner view first.
        if (_bannerView == null)
        {
            CreateBannerView();
        }
        ListenToBannerAdEvents();

        // create our request used to load the ad.
        var adRequest = new AdRequest();
        adRequest.Keywords.Add("unity-admob-sample");

        // send the request to load the ad.
        Debug.Log("Loading banner ad.");
        _bannerView.LoadAd(adRequest);
    }

    private void CreateBannerView()
    {
        // If we already have a banner, destroy the old one.
        if (_bannerView != null)
        {
            DestroyBannerView();
        }

        // Create a 320x50 banner at top of the screen
        _bannerView = new BannerView(bannerId, AdSize.Banner, AdPosition.Top);
    }

    public void DestroyBannerView()
    {
        if (_bannerView != null)
        {
            Debug.Log("Destroying banner view.");
            _bannerView.Destroy();
            _bannerView = null;
        }
    }

    private void ListenToBannerAdEvents()
    {
        // Raised when an ad is loaded into the banner view.
        _bannerView.OnBannerAdLoaded += () =>
        {
            Debug.Log("Banner view loaded an ad with response : "
                + _bannerView.GetResponseInfo());
        };
        // Raised when an ad fails to load into the banner view.
        _bannerView.OnBannerAdLoadFailed += (LoadAdError error) =>
        {
            Debug.LogError("Banner view failed to load an ad with error : "
                + error);
        };
        // Raised when the ad is estimated to have earned money.
        _bannerView.OnAdPaid += (AdValue adValue) =>
        {
            Debug.Log(String.Format("Banner view paid {0} {1}.",
                adValue.Value,
                adValue.CurrencyCode));
        };
        // Raised when an impression is recorded for an ad.
        _bannerView.OnAdImpressionRecorded += () =>
        {
            Debug.Log("Banner view recorded an impression.");
        };
        // Raised when a click is recorded for an ad.
        _bannerView.OnAdClicked += () =>
        {
            Debug.Log("Banner view was clicked.");
        };
        // Raised when an ad opened full screen content.
        _bannerView.OnAdFullScreenContentOpened += () =>
        {
            Debug.Log("Banner view full screen content opened.");
        };
        // Raised when the ad closed full screen content.
        _bannerView.OnAdFullScreenContentClosed += () =>
        {
            Debug.Log("Banner view full screen content closed.");
        };
    }
    #endregion

    #region Interstitial Ads
    private void LoadInterstitialAd()
    {
        // Clean up the old ad before loading a new one.
        if (_interstitialAd != null)
        {
            _interstitialAd.Destroy();
            _interstitialAd = null;
        }

        Debug.Log("Loading the interstitial ad.");

        // create our request used to load the ad.
        var adRequest = new AdRequest();

        // send the request to load the ad.
        InterstitialAd.Load(interId, adRequest, (InterstitialAd ad, LoadAdError error) =>
        {
            // if error is not null, the load request failed.
            if (error != null || ad == null)
            {
                Debug.LogError("interstitial ad failed to load an ad " +
                               "with error : " + error);
                return;
            }

            Debug.Log("Interstitial ad loaded with response : "
                      + ad.GetResponseInfo());

            _interstitialAd = ad;
            InterstitialEvent(_interstitialAd);
            InterstitialReloadHandler(_interstitialAd);
        });
    }

    public void ShowInterstitialAd()
    {
        if (_interstitialAd != null && _interstitialAd.CanShowAd())
        {
            Debug.Log("Showing interstitial ad.");
            _interstitialAd.Show();
        }
        else
        {
            Debug.LogError("Interstitial ad is not ready yet.");
            LoadInterstitialAd();
        }
    }

    private void GiveInterReward()
    {
        Debug.Log("Inter Ads Reward Given");
    }

    public bool IsInterstitialAdReady()
    {
        if (_interstitialAd != null && _interstitialAd.CanShowAd())
            return true;
        else
            return false;
    }

    private void InterstitialEvent(InterstitialAd interstitialAd)
    {
        // Raised when the ad is estimated to have earned money.
        interstitialAd.OnAdPaid += (AdValue adValue) =>
        {
            Debug.Log(String.Format("Interstitial ad paid {0} {1}.",
                adValue.Value,
                adValue.CurrencyCode));
            if (interRewardEvent != null)
                interRewardEvent.Invoke();
        };
        // Raised when an impression is recorded for an ad.
        interstitialAd.OnAdImpressionRecorded += () =>
        {
            Debug.Log("Interstitial ad recorded an impression.");
        };
        // Raised when a click is recorded for an ad.
        interstitialAd.OnAdClicked += () =>
        {
            Debug.Log("Interstitial ad was clicked.");
        };
        // Raised when an ad opened full screen content.
        interstitialAd.OnAdFullScreenContentOpened += () =>
        {
            Debug.Log("Interstitial ad full screen content opened.");
        };
        // Raised when the ad closed full screen content.
        interstitialAd.OnAdFullScreenContentClosed += () =>
        {
            Debug.Log("Interstitial ad full screen content closed.");
        };
        // Raised when the ad failed to open full screen content.
        interstitialAd.OnAdFullScreenContentFailed += (AdError error) =>
        {
            Debug.LogError("Interstitial ad failed to open full screen content " +
                           "with error : " + error);
        };
    }

    private void InterstitialReloadHandler(InterstitialAd interstitialAd)
    {
        // Raised when the ad closed full screen content.
        interstitialAd.OnAdFullScreenContentClosed += () =>
        {
            Debug.Log("Interstitial Ad full screen content closed.");

            // Reload the ad so that we can show another as soon as possible.
            LoadInterstitialAd();
            if (interRewardEvent != null)
                interRewardEvent.Invoke();
        };
        // Raised when the ad failed to open full screen content.
        interstitialAd.OnAdFullScreenContentFailed += (AdError error) =>
        {
            Debug.LogError("Interstitial ad failed to open full screen content " +
                           "with error : " + error);

            // Reload the ad so that we can show another as soon as possible.
            LoadInterstitialAd();
        };
    }
    #endregion

    // Dán đè toàn bộ "#region Rewareded Ads ... #endregion" trong GoogleAdsManager.cs
    #region Rewareded Ads
    private bool _isLoadingRewarded;

    private void LoadRewardedAd()
    {
        if (_isLoadingRewarded)
            return;

        // Clean up the old ad before loading a new one.
        if (_rewardedAd != null)
        {
            _rewardedAd.Destroy();
            _rewardedAd = null;
        }

        Debug.Log("Loading the rewarded ad.");
        _isLoadingRewarded = true;

        RewardedAd.Load(rewardedId, new AdRequest(), (RewardedAd ad, LoadAdError error) =>
        {
            _isLoadingRewarded = false;

            if (error != null || ad == null)
            {
                Debug.LogError("Rewarded ad failed to load an ad with error : " + error);
                return;
            }

            Debug.Log("Rewarded ad loaded with response : " + ad.GetResponseInfo());

            _rewardedAd = ad;
            RewaredEvent(_rewardedAd);
            RewardedReloadHandler(_rewardedAd);
        });
    }

    // Giữ hàm cũ cho các chỗ đang gọi (code hoặc button trong Inspector)
    public void ShowRewardedAd()
    {
        ShowRewardedAd(null, null);
    }

    // Trả về false nếu quảng cáo chưa sẵn sàng hoặc lỗi khi mở (khi đó không callback nào được gọi)
    public bool ShowRewardedAd(Action onRewarded, Action onClosed, Action onFailedToShow = null)
    {
        if (_rewardedAd == null || !_rewardedAd.CanShowAd())
        {
            LoadRewardedAd();
            return false;
        }

        RewardedAd ad = _rewardedAd;
        bool finished = false;
        ad.OnAdFullScreenContentClosed += () =>
        {
            if (finished) return;
            finished = true;
            onClosed?.Invoke();
        };
        ad.OnAdFullScreenContentFailed += (AdError error) =>
        {
            if (finished) return;
            finished = true;
            if (onFailedToShow != null)
                onFailedToShow.Invoke();
            else
                onClosed?.Invoke();
        };

        try
        {
            ad.Show((Reward reward) =>
            {
                RewardedEndEvent?.Invoke();
                onRewarded?.Invoke();
                Debug.Log($"Rewarded ad rewarded the user. Type: {reward.Type}, amount: {reward.Amount}.");
            });
            return true;
        }
        catch (Exception e)
        {
            finished = true;
            Debug.LogError($"Rewarded ad threw an exception while showing: {e}");
            LoadRewardedAd();
            return false;
        }
    }

    public void GiveRewarededReward()
    {
        Debug.Log("Rewared Ads Reward Given");
    }

    private void RewaredEvent(RewardedAd ad)
    {
        ad.OnAdPaid += (AdValue adValue) =>
            Debug.Log($"Rewarded ad paid {adValue.Value} {adValue.CurrencyCode}.");
        ad.OnAdImpressionRecorded += () => Debug.Log("Rewarded ad recorded an impression.");
        ad.OnAdClicked += () => Debug.Log("Rewarded ad was clicked.");
        ad.OnAdFullScreenContentOpened += () => Debug.Log("Rewarded ad full screen content opened.");
    }

    private void RewardedReloadHandler(RewardedAd ad)
    {
        ad.OnAdFullScreenContentClosed += () =>
        {
            Debug.Log("Rewarded Ad full screen content closed.");
            LoadRewardedAd();
        };
        ad.OnAdFullScreenContentFailed += (AdError error) =>
        {
            Debug.LogError("Rewarded ad failed to open full screen content with error : " + error);
            LoadRewardedAd();
        };
    }
    #endregion
}