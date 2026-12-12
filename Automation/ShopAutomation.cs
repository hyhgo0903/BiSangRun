using BiSangRun.GameData;
using BiSangRun.Utility;
using ImageFinderNS;
using System.Diagnostics;
using System.Drawing.Imaging;

namespace BiSangRun.Automation;

/// <summary>
/// 진행 상황. IncludeProgress면 화면에 시도 횟수와 구매 횟수를 함께 표시한다.
/// </summary>
internal sealed record ShopStatus(
  string Message,
  bool IncludeProgress,
  int TrialCount,
  decimal MaxTrialCount,
  int MysticPurchaseCount,
  int CovenantPurchaseCount);

internal interface IShopReporter
{
  /// <summary>작업 스레드에서 호출된다. 블로킹하지 않아야 한다.</summary>
  void Report(ShopStatus status);

  /// <summary>작업 스레드에서 호출된다. 음성 출력 등 블로킹 가능.</summary>
  void Announce(string text);
}

internal sealed record SearchResult(bool ScanStopped, IReadOnlyList<FoundShopItem> Items)
{
  public static SearchResult Stopped { get; } = new(true, []);
}

/// <summary>
/// 비밀상점 새로고침 → 검색 → 구매 흐름. UI를 모르고 IShopReporter로만 상태를 알린다.
/// </summary>
internal sealed class ShopAutomation(
  GameWindow window,
  IReadOnlyList<ImageGameData> catalog,
  Image refreshPopupImage,
  Image purchasePopupImage,
  IShopReporter reporter)
{
  private const string DebugScreenshotFileName = "디버그용.BMP";
  private const string StopScreenshotFileName = "마지막중지화면.PNG";

  private int trialCount;
  private decimal maxTrialCount;
  private int covenantPurchaseCount;
  private int mysticPurchaseCount;
  private int consecutivePurchaseFailCount;

  private enum PurchaseResult
  {
    Purchased,

    /// <summary>구매되지 않음. 화면은 정상 상태라 재시도 가능</summary>
    Failed,

    /// <summary>창 크기 변경 등으로 검색 불가</summary>
    ScanStopped,

    /// <summary>구입 버튼을 눌러도 구매 팝업이 뜨지 않음. 다른 창이 떠 있을 수 있어 즉시 중지</summary>
    PopupNotOpened,

    /// <summary>구매 팝업이 닫히지 않음. 화면이 예상 밖 상태라 즉시 중지</summary>
    PopupStuck,
  }

  /// <summary>
  /// 중지 요청 시 "중지 됨."을 알리고 정상 종료한다. 그 외 예외는 호출자에게 전달된다.
  /// </summary>
  public async Task RunAsync(SearchSettings settings, CancellationToken ct)
  {
    this.trialCount = 0;
    this.maxTrialCount = settings.MaxTrialCount;
    this.covenantPurchaseCount = 0;
    this.mysticPurchaseCount = 0;
    this.consecutivePurchaseFailCount = 0;

    try
    {
      await this.RunLoopAsync(settings, ct);
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested)
    {
      this.Report(@"중지 됨.");
    }
  }

  /// <summary>
  /// 현재 상점 목록에서 아이템을 찾는다. 창 크기가 바뀌었으면 Stopped.
  /// </summary>
  public SearchResult FindItems(SearchSettings settings, bool saveDebugImage = false)
  {
    if (window.IsSizeValid() is false)
    {
      this.Report("창 크기가 변경되었음. 중지합니다", false);
      window.Invalidate();
      return SearchResult.Stopped;
    }

    using var screenshot = window.Capture(Constants.ShopListRegion);
    if (saveDebugImage)
    {
      try
      {
        screenshot.Save(AppResources.GetResourcePath(DebugScreenshotFileName), ImageFormat.Bmp);
      }
      catch (Exception)
      {
        // 저장 위치에 쓰기 권한이 없어도 디버그 검색 결과 표시는 계속
      }
    }

    ImageFinder.SetSource(screenshot);
    var items = new List<FoundShopItem>();

    foreach (var gameData in catalog)
    {
      if (ShopItemRules.ShouldSearch(gameData.ItemType, settings) is false)
      {
        continue;
      }

      foreach (var find in ImageFinder.Find(gameData.Image, gameData.Similarity))
      {
        // 아이콘 중앙(창 기준) → 같은 줄 구입 버튼 중앙(클라이언트 기준)
        var iconCenterY = Constants.ShopSearchTop + find.Zone.Top + (find.Zone.Height / 2);
        var buyY = iconCenterY - Constants.WindowToClientOffsetY + Constants.ShopBuyButtonBelowIconY;
        var item = new FoundShopItem(
          gameData.ItemType,
          gameData.Name,
          find.Similarity,
          Constants.ShopBuyButtonCenterX,
          buyY);

        ShopItemRules.AddDeduplicated(items, item, Constants.MatchDeduplicateYThreshold);
      }
    }

    return new SearchResult(false, items.OrderBy(item => item.BuyY).ToList());
  }

  private async Task RunLoopAsync(SearchSettings settings, CancellationToken ct)
  {
    while (this.trialCount < settings.MaxTrialCount)
    {
      ct.ThrowIfCancellationRequested();
      ++this.trialCount;

      this.Report(@"새로고침 중... 비밀상점 창 마우스조작하면 안 됨!");
      var refreshError = await this.RefreshShopAsync(ct);
      if (refreshError is not null)
      {
        this.StopWithAlert(refreshError, settings);
        return;
      }

      // 이번 새로고침에서 구매한 종류. 성약·신비는 새로고침마다 종류별로 최대 1개라
      // 산 뒤 같은 종류가 보이면(스크롤 후 포함) 구매 완료 칸이므로 다시 누르지 않는다
      var purchasedTypes = new HashSet<ShopItemType>();

      if (await this.ProcessVisibleItemsAsync(settings, purchasedTypes, ct))
      {
        return;
      }

      using (var beforeScroll = window.Capture(Constants.ShopListRegion))
      {
        window.ScrollDown();
        await this.WaitForShopListSettledAsync(beforeScroll, Constants.ScrollSettleTimeoutMs, ct);
      }

      if (await this.ProcessVisibleItemsAsync(settings, purchasedTypes, ct))
      {
        return;
      }
    }

    this.Report(@"탐색 완료.");
  }

  /// <summary>
  /// 갱신 버튼 → 확인 팝업 확인 → 확인 클릭 → 팝업 닫힘 확인 → 목록 갱신·안정화 대기.
  /// 팝업이 열린 채 남지 않도록 클릭 구간은 취소하지 않는다.
  /// </summary>
  /// <returns>실패 사유. 성공이면 null</returns>
  private async Task<string?> RefreshShopAsync(CancellationToken ct)
  {
    if (window.IsSizeValid() is false)
    {
      window.Invalidate();
      return @"창 크기가 변경되었음. 중지합니다";
    }

    using var before = window.Capture(Constants.ShopListRegion);

    var popupOpened = await this.ClickUntilAsync(
      Constants.RefreshXSize,
      Constants.RefreshYSize,
      this.IsRefreshPopupVisible);
    if (popupOpened is false)
    {
      return @"갱신 확인 팝업이 뜨지 않음. 하늘석 부족 등 화면 확인 필요";
    }

    var popupClosed = await this.ClickUntilAsync(
      Constants.DetermineXSize,
      Constants.DetermineYSize,
      () => this.IsRefreshPopupVisible() is false);
    if (popupClosed is false)
    {
      return @"갱신 확인 버튼이 눌리지 않음. 화면 확인 필요";
    }

    // 네트워크 지연으로 목록이 늦게 바뀌어도 새 목록이 그려진 뒤에 검색하도록 대기.
    // 시간 안에 변화가 감지되지 않아도 검색은 진행 (같은 목록 재검색은 무해, 하늘석 부족 등은 다음 갱신에서 팝업 미표시로 걸러짐)
    await Task.Delay(Constants.RefreshMinSettleMs, ct);
    await this.WaitForShopListSettledAsync(before, Constants.RefreshSettleTimeoutMs, ct);
    return null;
  }

  /// <returns>탐색을 끝내야 하면 true</returns>
  private async Task<bool> ProcessVisibleItemsAsync(
    SearchSettings settings,
    HashSet<ShopItemType> purchasedTypes,
    CancellationToken ct)
  {
    for (var scanCount = 0; scanCount < Constants.MaxPurchaseScanCount; ++scanCount)
    {
      ct.ThrowIfCancellationRequested();

      var foundItems = this.FindItems(settings);
      if (foundItems.ScanStopped)
      {
        return true;
      }

      var action = ShopItemRules.Decide(foundItems.Items, settings, purchasedTypes);
      switch (action.Kind)
      {
        case ScanActionKind.Continue:
          return false;

        case ScanActionKind.NotifyAndStop:
          this.Announce($"{action.Item!.Name} 발견!", settings);
          return true;
      }

      var target = action.Item!;
      var result = await this.PurchaseAndVerifyAsync(target, settings, ct);
      if (result == PurchaseResult.ScanStopped)
      {
        return true;
      }

      if (result == PurchaseResult.PopupNotOpened)
      {
        // 아직 사지 않은 종류인데 팝업이 안 뜸: 재화 부족 등 다른 창일 수 있으므로 더 누르지 않고 중지
        this.StopWithAlert($"{target.Name} 구매 팝업이 뜨지 않음. 화면 확인 필요", settings);
        return true;
      }

      if (result == PurchaseResult.PopupStuck)
      {
        this.StopWithAlert(@"구매 확인 버튼이 눌리지 않음. 화면 확인 필요", settings);
        return true;
      }

      // 구매 팝업까지 정상 처리된 종류는 이번 새로고침에서 다시 사지 않음
      purchasedTypes.Add(target.ItemType);

      if (result == PurchaseResult.Purchased)
      {
        this.consecutivePurchaseFailCount = 0;
        continue;
      }

      // 실패한 종류는 다시 시도하지 않으므로, 골드 부족처럼 계속 실패하는 상황은 실행 전체에 걸친 연속 실패로 판단
      ++this.consecutivePurchaseFailCount;
      if (this.consecutivePurchaseFailCount >= Constants.MaxPurchaseFailCount)
      {
        this.StopWithAlert($"{target.Name} 구매 실패가 반복됨. 화면 확인 필요", settings);
        return true;
      }
    }

    this.StopWithAlert(@"구매 후 재탐색 제한 도달. 안전을 위해 중지", settings);
    return true;
  }

  private async Task<PurchaseResult> PurchaseAndVerifyAsync(FoundShopItem target, SearchSettings settings, CancellationToken ct)
  {
    ct.ThrowIfCancellationRequested();
    this.Report($"{target.Name} 구매 시도");

    // 구입 → 팝업 확인 → 구매 → 팝업 닫힘 → 목록 반영 대기는 하나의 트랜잭션:
    // 중간 취소 시 구매 팝업이 남거나 카운트가 누락되므로 끝까지 수행
    using var before = window.Capture(Constants.ShopListRegion);

    var popupOpened = await this.ClickUntilAsync(
      target.BuyX,
      target.BuyY,
      this.IsPurchasePopupVisible);
    if (popupOpened is false)
    {
      return PurchaseResult.PopupNotOpened;
    }

    var popupClosed = await this.ClickUntilAsync(
      Constants.PurchaseConfirmX,
      Constants.PurchaseConfirmY,
      () => this.IsPurchasePopupVisible() is false);
    if (popupClosed is false)
    {
      return PurchaseResult.PopupStuck;
    }

    // 구매 완료 표시가 목록에 반영될 때까지 대기 (감지 못 하면 시간 초과 후 검증으로 판단)
    await this.WaitForShopListSettledAsync(before, Constants.PurchaseSettleTimeoutMs, CancellationToken.None);

    // 구매 완료 표시가 늦게 뜨는 경우를 위해 한 번 더 확인한 뒤 실패로 판단 (성공한 구매가 실패로 집계되지 않게)
    for (var check = 0; check < Constants.PurchaseVerifyCount; ++check)
    {
      if (check > 0)
      {
        await Task.Delay(Constants.PurchaseReverifyDelayMs, CancellationToken.None);
      }

      var verification = this.FindItems(settings);
      if (verification.ScanStopped)
      {
        return PurchaseResult.ScanStopped;
      }

      var stillVisible = verification.Items.Any(item =>
        ShopItemRules.IsSameSlot(item, target, Constants.MatchDeduplicateYThreshold));
      if (stillVisible is false)
      {
        this.AddPurchaseCount(target.ItemType);
        return PurchaseResult.Purchased;
      }
    }

    this.Report($"{target.Name} 구매 완료 확인 안 됨");
    return PurchaseResult.Failed;
  }

  /// <summary>
  /// 클릭 후 condition이 참이 될 때까지 기다리고, 시간 안에 안 되면 다시 클릭한다.
  /// </summary>
  private async Task<bool> ClickUntilAsync(int x, int y, Func<bool> condition)
  {
    for (var attempt = 0; attempt < Constants.ClickRetryCount; ++attempt)
    {
      // 렉으로 반응이 늦게 온 경우, 재클릭이 엉뚱한 곳(팝업 닫힌 뒤의 목록 등)에 떨어지지 않게 직전에 한 번 더 확인
      if (attempt > 0 && condition())
      {
        return true;
      }

      await window.ClickAsync(x, y, CancellationToken.None);
      if (await WaitUntilAsync(condition, Constants.UiResponseTimeoutMs, CancellationToken.None))
      {
        return true;
      }
    }

    return false;
  }

  private static async Task<bool> WaitUntilAsync(Func<bool> condition, int timeoutMs, CancellationToken ct)
  {
    var stopwatch = Stopwatch.StartNew();
    while (true)
    {
      if (condition())
      {
        return true;
      }

      if (stopwatch.ElapsedMilliseconds >= timeoutMs)
      {
        return false;
      }

      await Task.Delay(Constants.ScreenPollIntervalMs, ct);
    }
  }

  /// <summary>
  /// 목록이 before와 다르면서 더 이상 움직이지 않을 때까지 기다린다.
  /// </summary>
  /// <returns>새 목록으로 안정화되면 true, 시간 초과면 false</returns>
  private async Task<bool> WaitForShopListSettledAsync(Bitmap before, int timeoutMs, CancellationToken ct)
  {
    var detector = new ScreenSettleDetector(
      Constants.ShopListChangedThreshold,
      Constants.ShopListStableThreshold,
      Constants.ShopListStableCount);
    var stopwatch = Stopwatch.StartNew();
    Bitmap? previous = null;

    try
    {
      while (stopwatch.ElapsedMilliseconds < timeoutMs)
      {
        await Task.Delay(Constants.ScreenPollIntervalMs, ct);
        var current = window.Capture(Constants.ShopListRegion);
        try
        {
          var diffFromBefore = ImageDiff.MeanAbsoluteDifference(before, current);
          double? diffFromPrevious = previous is null
            ? null
            : ImageDiff.MeanAbsoluteDifference(previous, current);

          if (detector.Observe(diffFromBefore, diffFromPrevious))
          {
            return true;
          }
        }
        finally
        {
          previous?.Dispose();
          previous = current;
        }
      }
    }
    finally
    {
      previous?.Dispose();
    }

    return false;
  }

  private bool IsRefreshPopupVisible()
  {
    return this.IsVisible(refreshPopupImage, Constants.RefreshPopupTextRegion, Constants.RefreshPopupSimilarity);
  }

  private bool IsPurchasePopupVisible()
  {
    return this.IsVisible(purchasePopupImage, Constants.PurchasePopupTextRegion, Constants.PurchasePopupSimilarity);
  }

  private bool IsVisible(Image template, Rectangle windowRelativeRegion, float similarity)
  {
    using var screenshot = window.Capture(windowRelativeRegion);
    ImageFinder.SetSource(screenshot);
    return ImageFinder.Find(template, similarity).Count > 0;
  }

  private void AddPurchaseCount(ShopItemType itemType)
  {
    switch (itemType)
    {
      case ShopItemType.CovenantBookmark:
        ++this.covenantPurchaseCount;
        break;
      case ShopItemType.MysticMedal:
        ++this.mysticPurchaseCount;
        break;
    }
  }

  /// <summary>
  /// 예상 밖 상황으로 중지할 때: 원인 파악용으로 게임 화면을 저장하고 알린다.
  /// </summary>
  private void StopWithAlert(string text, SearchSettings settings)
  {
    try
    {
      using var screenshot = window.Capture(new Rectangle(0, 0, Constants.XWinSize, Constants.YWinSize));
      screenshot.Save(AppResources.GetOutputPath(StopScreenshotFileName), ImageFormat.Png);
    }
    catch (Exception)
    {
      // 화면 저장 실패는 중지 처리를 막지 않음
    }

    this.Announce(text, settings);
  }

  private void Announce(string text, SearchSettings settings)
  {
    this.Report(text);
    if (settings.Sound)
    {
      reporter.Announce(text);
    }
  }

  private void Report(string message, bool includeProgress = true)
  {
    reporter.Report(new ShopStatus(
      message,
      includeProgress,
      this.trialCount,
      this.maxTrialCount,
      this.mysticPurchaseCount,
      this.covenantPurchaseCount));
  }
}
