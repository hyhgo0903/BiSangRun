using BiSangRun.GameData;
using BiSangRun.Utility;
using ImageFinderNS;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Speech.Synthesis;

namespace BiSangRun;

public partial class BiSangRun : Form
{
  [DllImport("user32.dll")]
  private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

  [DllImport("user32.dll")]
  private static extern bool GetWindowRect(IntPtr hWnd, out Rect lpRect);

  [DllImport("user32.dll")]
  private static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

  private const string PreferredVoiceName = "Microsoft Heami Desktop";

  private int trialCount;
  private int covenantPurchaseCount;
  private int mysticPurchaseCount;
  private decimal maxTrialCount;
  private IntPtr processWindow;
  private readonly IReadOnlyList<ImageGameData> imageGameDataList;
  private readonly Image refreshPopupImage;
  private volatile bool initialize;
  private bool isRunning;
  private CancellationTokenSource? runCts;
  private Task? runTask;
  private bool isClosingAfterRun;
  private readonly SpeechSynthesizer? speechSynthesizer;

  public BiSangRun()
  {
    this.InitializeComponent();
    this.maxTrialCount = this.maximumNumericUpDown.Value;
    this.mainPictureBox.Image = Image.FromFile("Resources/대기화면.PNG");
    this.refreshPopupImage = Image.FromFile("Resources/갱신확인팝업.PNG");
    this.FormClosing += this.BiSangRun_FormClosing;
    this.FormClosed += (_, _) => this.speechSynthesizer?.Dispose();

    this.imageGameDataList =
    [
      new ImageGameData("Resources/성약.PNG", "성약", 0.8f, false, ShopItemType.CovenantBookmark),
      new ImageGameData("Resources/신비.PNG", "신비", 0.8f, false, ShopItemType.MysticMedal),
      new ImageGameData("Resources/85제장비.PNG", "85제장비", 0.94f, true, ShopItemType.Equipment85),
      new ImageGameData("Resources/85제장비2.PNG", "85제장비", 0.94f, true, ShopItemType.Equipment85),
    ];

    this.speechSynthesizer = CreateSpeechSynthesizer();
    if (this.speechSynthesizer is null)
    {
      this.soundCheckBox.Checked = false;
      this.soundCheckBox.Enabled = false;
    }
  }

  private static SpeechSynthesizer? CreateSpeechSynthesizer()
  {
    SpeechSynthesizer synthesizer;
    try
    {
      synthesizer = new SpeechSynthesizer();
    }
    catch (Exception)
    {
      // 음성 엔진을 쓸 수 없는 환경: 사운드 기능만 끄고 앱은 계속 동작
      return null;
    }

    try
    {
      synthesizer.SetOutputToDefaultAudioDevice();
      synthesizer.Volume = 100;
    }
    catch (Exception)
    {
      // 출력 장치 없음
      synthesizer.Dispose();
      return null;
    }

    try
    {
      synthesizer.SelectVoice(PreferredVoiceName);
    }
    catch (Exception)
    {
      // 한국어 음성이 설치되지 않은 PC: 기본 음성으로 대체
    }

    return synthesizer;
  }

  private void initializeButton_Click(object sender, EventArgs e)
  {
    if (this.isRunning)
    {
      this.label1.Text = @"실행 중에는 초기화할 수 없음";
      return;
    }

    // 재초기화가 실패하면 이전 성공 상태가 남지 않도록 먼저 해제
    this.initialize = false;
    this.processWindow = IntPtr.Zero;

    var processes = Process.GetProcessesByName("EpicSeven");
    IntPtr window;
    try
    {
      if (processes.Length != 1)
      {
        this.label1.Text = processes.Length == 0
          ? @"프로세스 검색실패"
          : @"게임 프로세스가 여러 개 실행 중";
        return;
      }

      window = processes[0].MainWindowHandle;
    }
    finally
    {
      foreach (var process in processes)
      {
        process.Dispose();
      }
    }

    if (window == IntPtr.Zero)
    {
      this.label1.Text = @"게임 창을 찾을 수 없음 (최소화 상태인지 확인)";
      return;
    }

    SetWindowPos(
      window,
      Constants.HWndTopmost,
      0,
      0,
      Constants.XWinSize,
      Constants.YWinSize,
      Constants.NoMove);

    GetWindowRect(window, out var rect);
    var processRect = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);

    bool isShopScreen;
    using (var checkImage = Image.FromFile("Resources/비상화면체크용.PNG"))
    using (var screenshot = ImageFinder.MakeScreenshot(processRect))
    {
      ImageFinder.SetSource(screenshot);
      isShopScreen = ImageFinder.Find(checkImage, 0.8f).Count > 0;
    }

    if (isShopScreen is false)
    {
      // 실패 시 항상 위 상태를 남기지 않음
      SetWindowPos(window, Constants.HWndNoTopmost, 0, 0, 0, 0, Constants.NoMove | Constants.NoSize);
      this.label1.Text = @"초기화 실패. 비밀상점 화면이 아님";
      return;
    }

    this.processWindow = window;
    this.initialize = true;
    this.label1.Text = @"초기화 완료. 비밀상점 창 크기를 바꾸면 안 됨 (다시 초기화 필요)";
  }

  private async void startButton_Click(object sender, EventArgs e)
  {
    if (this.initialize is false)
    {
      this.SetLabel2TextSafe(@"초기화 먼저 해야 함");
      return;
    }

    if (this.isRunning)
    {
      this.SetLabel2TextSafe(@"이미 실행 중", false);
      return;
    }

    // 실행 상태와 토큰은 UI 스레드에서 즉시 확정해야 연타/즉시 중지에 안전함
    using var cts = new CancellationTokenSource();
    this.runCts = cts;

    try
    {
      this.SetRunningState(true);
      var settings = this.CreateSearchSettings();
      this.runTask = Task.Run(() => this.RunAsync(settings, cts.Token));
      await this.runTask;
    }
    catch (OperationCanceledException)
    {
      this.SetLabel2TextSafe(@"중지 됨.");
    }
    catch (Exception ex)
    {
      this.SetLabel2TextSafe($"오류로 중지: {ex.Message}", false);
    }
    finally
    {
      this.runCts = null;
      this.SetRunningState(false);
    }
  }

  private async Task RunAsync(SearchSettings settings, CancellationToken ct)
  {
    this.trialCount = 0;
    this.covenantPurchaseCount = 0;
    this.mysticPurchaseCount = 0;

    while (this.trialCount < settings.MaxTrialCount)
    {
      ct.ThrowIfCancellationRequested();
      ++this.trialCount;

      this.SetLabel2TextSafe(@"새로고침 중... 비밀상점 창 마우스조작하면 안 됨!");
      var refreshError = await this.RefreshShopAsync(ct);
      if (refreshError is not null)
      {
        this.NotifyStop(refreshError, settings);
        return;
      }

      if (await this.ProcessVisibleItemsAsync(settings, ct))
      {
        return;
      }

      using (var beforeScroll = this.CaptureShopList())
      {
        PostMessage(this.processWindow, MouseOperations.Wheel, Constants.WParam, IntPtr.Zero);
        await this.WaitForShopListSettledAsync(beforeScroll, Constants.ScrollSettleTimeoutMs, ct);
      }

      if (await this.ProcessVisibleItemsAsync(settings, ct))
      {
        return;
      }
    }

    this.SetLabel2TextSafe(@"탐색 완료.");
  }

  /// <summary>
  /// 갱신 버튼 → 확인 팝업 확인 → 확인 클릭 → 팝업 닫힘 확인 → 목록 갱신·안정화 대기.
  /// 팝업이 열린 채 남지 않도록 클릭 구간은 취소하지 않는다.
  /// </summary>
  /// <returns>실패 사유. 성공이면 null</returns>
  private async Task<string?> RefreshShopAsync(CancellationToken ct)
  {
    if (this.IsWindowSizeValid() is false)
    {
      this.initialize = false;
      return @"창 크기가 변경되었음. 중지합니다";
    }

    using var before = this.CaptureShopList();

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

      await this.ClickAsync(x, y, CancellationToken.None);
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
  /// 목록이 "before와 다르면서 더 이상 움직이지 않는" 상태가 연속으로 유지될 때까지 기다린다.
  /// 팝업이 페이드아웃되며 예전 목록이 다시 드러나는 경우는 before와 같아지므로 안정 상태로 치지 않는다.
  /// </summary>
  /// <returns>새 목록으로 안정화되면 true, 시간 초과면 false</returns>
  private async Task<bool> WaitForShopListSettledAsync(Bitmap before, int timeoutMs, CancellationToken ct)
  {
    var stopwatch = Stopwatch.StartNew();
    var stableCount = 0;
    Bitmap? previous = null;

    try
    {
      while (stopwatch.ElapsedMilliseconds < timeoutMs)
      {
        await Task.Delay(Constants.ScreenPollIntervalMs, ct);
        var current = this.CaptureShopList();
        try
        {
          var isDifferentFromBefore =
            ImageDiff.MeanAbsoluteDifference(before, current) >= Constants.ShopListChangedThreshold;
          var isStable = previous is not null
            && ImageDiff.MeanAbsoluteDifference(previous, current) <= Constants.ShopListStableThreshold;

          stableCount = isDifferentFromBefore && isStable ? stableCount + 1 : 0;
          if (stableCount >= Constants.ShopListStableCount)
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
    using var screenshot = ImageFinder.MakeScreenshot(this.ToScreenRectangle(Constants.RefreshPopupTextRegion));
    ImageFinder.SetSource(screenshot);
    return ImageFinder.Find(this.refreshPopupImage, Constants.RefreshPopupSimilarity).Count > 0;
  }

  private Bitmap CaptureShopList()
  {
    var region = Rectangle.FromLTRB(
      Constants.ShopSearchLeft,
      Constants.ShopSearchTop,
      Constants.XWinSize,
      Constants.YWinSize);
    return ImageFinder.MakeScreenshot(this.ToScreenRectangle(region));
  }

  /// <summary>
  /// GetWindowRect 기준 상대 영역을 화면 좌표로 변환
  /// </summary>
  private Rectangle ToScreenRectangle(Rectangle windowRelative)
  {
    if (GetWindowRect(this.processWindow, out var rect) is false)
    {
      // 게임이 종료된 경우: 엉뚱한 화면을 캡처하지 않도록 중지
      this.initialize = false;
      throw new InvalidOperationException("게임 창을 찾을 수 없음. 다시 초기화 필요");
    }

    return new Rectangle(
      rect.Left + windowRelative.X,
      rect.Top + windowRelative.Y,
      windowRelative.Width,
      windowRelative.Height);
  }

  private bool IsWindowSizeValid()
  {
    GetWindowRect(this.processWindow, out var rect);
    return (rect.Right - rect.Left == Constants.XWinSize) && (rect.Bottom - rect.Top == Constants.YWinSize);
  }

  /// <returns>탐색을 끝내야 하면 true</returns>
  private async Task<bool> ProcessVisibleItemsAsync(SearchSettings settings, CancellationToken ct)
  {
    var purchaseFailCount = 0;

    for (var scanCount = 0; scanCount < Constants.MaxPurchaseScanCount; ++scanCount)
    {
      ct.ThrowIfCancellationRequested();

      var foundItems = this.FindItems(settings);
      if (foundItems.ScanStopped)
      {
        return true;
      }

      if (foundItems.Items.Count == 0)
      {
        return false;
      }

      if (settings.AutoPurchase is false)
      {
        this.NotifyFound(foundItems.Items[0], settings);
        return true;
      }

      var equipment85 = foundItems.Items.FirstOrDefault(item => item.GameData.ItemType == ShopItemType.Equipment85);
      if (equipment85 is not null)
      {
        this.NotifyFound(equipment85, settings);
        return true;
      }

      var target = foundItems.Items
        .Where(item => this.ShouldPurchase(item.GameData, settings))
        .OrderBy(item => item.BuyY)
        .FirstOrDefault();

      if (target is null)
      {
        return false;
      }

      var result = await this.PurchaseAndVerifyAsync(target, settings, ct);
      if (result == PurchaseResult.ScanStopped)
      {
        return true;
      }

      if (result == PurchaseResult.Failed)
      {
        ++purchaseFailCount;
        if (purchaseFailCount >= Constants.MaxPurchaseFailCount)
        {
          // 골드 부족/팝업 잔류 등 예상 밖 상태에서 클릭이 쌓이지 않도록 즉시 중지
          this.NotifyStop($"{target.GameData.Name} 구매 실패. 화면 확인 필요", settings);
          return true;
        }
      }
    }

    this.SetLabel2TextSafe(@"구매 후 재탐색 제한 도달. 안전을 위해 중지", false);
    return true;
  }

  private async Task<PurchaseResult> PurchaseAndVerifyAsync(FoundShopItem target, SearchSettings settings, CancellationToken ct)
  {
    ct.ThrowIfCancellationRequested();
    this.SetLabel2TextSafe($"{target.GameData.Name} 구매 시도");

    // 구매 버튼 → 확인 → 완료 대기는 하나의 트랜잭션: 중간 취소 시 구매 팝업이 남거나 카운트가 누락되므로 끝까지 수행
    await this.ClickAsync(target.BuyX, target.BuyY, CancellationToken.None);
    await Task.Delay(Constants.PurchasePopupDelayMs, CancellationToken.None);
    await this.ClickAsync(Constants.PurchaseConfirmX, Constants.PurchaseConfirmY, CancellationToken.None);
    await Task.Delay(Constants.PurchaseCompleteDelayMs, CancellationToken.None);

    var verification = this.FindItems(settings);
    if (verification.ScanStopped)
    {
      return PurchaseResult.ScanStopped;
    }

    var stillVisible = verification.Items.Any(item => this.IsSameVisibleTarget(item, target));
    if (stillVisible)
    {
      this.SetLabel2TextSafe($"{target.GameData.Name} 구매 재확인 필요");
      return PurchaseResult.Failed;
    }

    this.AddPurchaseCount(target.GameData.ItemType);
    return PurchaseResult.Purchased;
  }

  private bool IsSameVisibleTarget(FoundShopItem item, FoundShopItem target)
  {
    return item.GameData.ItemType == target.GameData.ItemType
      && Math.Abs(item.BuyY - target.BuyY) <= Constants.MatchDeduplicateYThreshold;
  }

  /// <summary>
  /// 게임은 프레임 단위로 입력을 읽기 때문에 Down/Up이 같은 프레임에 들어가면 클릭이 무시된다.
  /// 비동기 PostMessage로 보내고 Down 상태를 몇 프레임 유지한다.
  /// </summary>
  private async Task ClickAsync(int x, int y, CancellationToken ct)
  {
    IntPtr lParam = (y << 16) | (x & 0xFFFF);
    PostMessage(this.processWindow, MouseOperations.Move, IntPtr.Zero, lParam);
    await Task.Delay(Constants.ClickMoveDelayMs, ct);

    PostMessage(this.processWindow, MouseOperations.LeftDown, MouseOperations.MkLButton, lParam);
    try
    {
      await Task.Delay(Constants.ClickHoldMs, ct);
    }
    finally
    {
      // 취소되더라도 버튼이 눌린 상태로 남지 않게 항상 Up을 보냄
      PostMessage(this.processWindow, MouseOperations.LeftUp, IntPtr.Zero, lParam);
    }
  }

  private SearchResult FindItems(SearchSettings settings, bool debug = false)
  {
    if (this.IsWindowSizeValid() is false)
    {
      this.SetLabel2TextSafe("창 크기가 변경되었음. 중지합니다", false);
      this.initialize = false;
      return SearchResult.Stopped;
    }

    GetWindowRect(this.processWindow, out var rect);

    var rectangle = Rectangle.FromLTRB(
      rect.Left + Constants.ShopSearchLeft,
      rect.Top + Constants.ShopSearchTop,
      rect.Right,
      rect.Bottom);

    using var screenshot = ImageFinder.MakeScreenshot(rectangle);
    if (debug)
    {
      screenshot.Save("Resources/디버그용.BMP", ImageFormat.Bmp);
    }

    ImageFinder.SetSource(screenshot);
    var items = new List<FoundShopItem>();

    foreach (var gameData in this.imageGameDataList)
    {
      if (this.ShouldSearch(gameData, settings) is false)
      {
        continue;
      }

      var finds = ImageFinder.Find(gameData.Image, gameData.Similarity);
      foreach (var find in finds)
      {
        var centerY = Constants.ShopSearchTop + find.Zone.Top + (find.Zone.Height / 2);
        var item = new FoundShopItem(
          gameData,
          find.Zone,
          find.Similarity,
          Constants.ShopBuyButtonCenterX,
          centerY);

        this.AddDeduplicated(items, item);
      }
    }

    return new SearchResult(false, items.OrderBy(item => item.BuyY).ToList());
  }

  private void AddDeduplicated(List<FoundShopItem> items, FoundShopItem item)
  {
    var sameItemIndex = items.FindIndex(existing =>
      existing.GameData.ItemType == item.GameData.ItemType
      && Math.Abs(existing.BuyY - item.BuyY) <= Constants.MatchDeduplicateYThreshold);

    if (sameItemIndex < 0)
    {
      items.Add(item);
      return;
    }

    if (item.Similarity > items[sameItemIndex].Similarity)
    {
      items[sameItemIndex] = item;
    }
  }

  private bool ShouldSearch(ImageGameData gameData, SearchSettings settings)
  {
    return gameData.ItemType != ShopItemType.Equipment85 || settings.IncludeEquipment85;
  }

  private bool ShouldPurchase(ImageGameData gameData, SearchSettings settings)
  {
    return gameData.ItemType switch
    {
      ShopItemType.CovenantBookmark => true,
      ShopItemType.MysticMedal => true,
      ShopItemType.Equipment85 => false,
      _ => false,
    };
  }

  private void NotifyFound(FoundShopItem item, SearchSettings settings)
  {
    var text = @$"{item.GameData.Name} 발견!";
    this.SetLabel2TextSafe(text);
    this.Speak(text, settings);
  }

  private void NotifyStop(string text, SearchSettings settings)
  {
    this.SetLabel2TextSafe(text);
    this.Speak(text, settings);
  }

  private void Speak(string text, SearchSettings settings)
  {
    if (settings.Sound is false || this.speechSynthesizer is null)
    {
      return;
    }

    try
    {
      this.speechSynthesizer.Speak(text);
    }
    catch (Exception)
    {
      // 음성 출력 실패는 탐색/구매 흐름을 막지 않음
    }
  }

  private void stopButton_Click(object sender, EventArgs e)
  {
    this.runCts?.Cancel();
  }

  private async void BiSangRun_FormClosing(object? sender, FormClosingEventArgs e)
  {
    if (this.runTask is null || this.runTask.IsCompleted)
    {
      return;
    }

    // 실행 중 종료: 작업을 먼저 끝낸 뒤 다시 닫는다 (해제된 컨트롤 접근 방지)
    e.Cancel = true;
    if (this.isClosingAfterRun)
    {
      return;
    }

    this.isClosingAfterRun = true;
    this.SetLabel2TextSafe(@"진행 중인 동작을 마치고 종료합니다...", false);
    this.runCts?.Cancel();
    try
    {
      await this.runTask;
    }
    catch (Exception)
    {
      // 종료 중이므로 무시
    }

    this.Close();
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

  private void SetLabel2TextSafe(string txt, bool append = true)
  {
    var purchaseCountText = $"신비 {this.mysticPurchaseCount}회 / 성약 {this.covenantPurchaseCount}회";
    var resultTxt = append
      ? $"{txt} {this.trialCount} / {this.maxTrialCount}{Environment.NewLine}{purchaseCountText}"
      : txt;

    this.RunOnUiThread(() => this.label2.Text = resultTxt);
  }

  /// <summary>
  /// 백그라운드에서 호출돼도 블로킹하지 않도록 BeginInvoke 사용 (종료 시 교착 방지)
  /// </summary>
  private void RunOnUiThread(Action action)
  {
    if (this.IsDisposed || this.IsHandleCreated is false)
    {
      return;
    }

    if (this.InvokeRequired is false)
    {
      action();
      return;
    }

    try
    {
      this.BeginInvoke(action);
    }
    catch (InvalidOperationException)
    {
      // 폼 핸들이 막 파괴된 경우
    }
  }

  private void SetRunningState(bool running)
  {
    this.isRunning = running;
    this.startButton.Enabled = running is false;
    this.initializeButton.Enabled = running is false;
  }

  private SearchSettings CreateSearchSettings()
  {
    return new SearchSettings(
      this.maximumNumericUpDown.Value,
      this.includeCheckBox.Checked,
      this.soundCheckBox.Checked,
      this.autoPurchaseCheckBox.Checked);
  }

  private void releaseTopButton_Click(object sender, EventArgs e)
  {
    if (this.initialize is false)
    {
      return;
    }

    SetWindowPos(
      this.processWindow,
      Constants.HWndNoTopmost,
      0,
      0,
      0,
      0,
      Constants.NoMove | Constants.NoSize);
  }

  private void maximumNumericUpDown_ValueChanged(object sender, EventArgs e)
  {
    this.maxTrialCount = this.maximumNumericUpDown.Value;
  }

  private void mainPictureBox_Click(object sender, EventArgs e)
  {
    if (this.initialize is false)
    {
      return;
    }

    // ImageFinder는 정적 전역 상태라 실행 중 동시 검색하면 결과가 섞임
    if (this.isRunning)
    {
      this.SetLabel2TextSafe(@"[Debug] 실행 중에는 사용할 수 없음", false);
      return;
    }

    var result = this.FindItems(this.CreateSearchSettings(), true);
    if (result.Items.Count == 0)
    {
      this.SetLabel2TextSafe(@"[Debug] 이미지 검색 결과 없음", false);
      return;
    }

    var text = string.Join(", ", result.Items.Select(item =>
      $"{item.GameData.Name}(Y:{item.BuyY}, {item.Similarity:0.00})"));
    this.SetLabel2TextSafe($"[Debug] {text}", false);
  }

  private enum PurchaseResult
  {
    Purchased,
    Failed,
    ScanStopped,
  }

  private sealed record SearchSettings(
    decimal MaxTrialCount,
    bool IncludeEquipment85,
    bool Sound,
    bool AutoPurchase);

  private sealed record FoundShopItem(
    ImageGameData GameData,
    Rectangle MatchZone,
    float Similarity,
    int BuyX,
    int BuyY);

  private sealed record SearchResult(bool ScanStopped, IReadOnlyList<FoundShopItem> Items)
  {
    public static SearchResult Stopped { get; } = new(true, []);
  }
}
