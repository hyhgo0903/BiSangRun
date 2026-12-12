using BiSangRun.Automation;
using BiSangRun.GameData;
using System.Speech.Synthesis;

namespace BiSangRun;

public partial class BiSangRun : Form, IShopReporter
{
  private const string PreferredVoiceName = "Microsoft Heami Desktop";

  private readonly IReadOnlyList<ImageGameData> catalog;
  private readonly Image shopScreenImage;
  private readonly Image refreshPopupImage;
  private readonly Image purchasePopupImage;
  private readonly SpeechSynthesizer? speechSynthesizer;
  private GameWindow? gameWindow;
  private ShopAutomation? automation;
  private bool isRunning;
  private CancellationTokenSource? runCts;
  private Task? runTask;
  private bool isClosingAfterRun;

  public BiSangRun()
  {
    this.InitializeComponent();
    this.mainPictureBox.Image = Image.FromFile("Resources/대기화면.PNG");
    this.shopScreenImage = Image.FromFile("Resources/비상화면체크용.PNG");
    this.refreshPopupImage = Image.FromFile("Resources/갱신확인팝업.PNG");
    this.purchasePopupImage = Image.FromFile("Resources/구매확인팝업.PNG");
    this.FormClosing += this.BiSangRun_FormClosing;
    this.FormClosed += (_, _) => this.speechSynthesizer?.Dispose();

    this.catalog =
    [
      new ImageGameData("Resources/성약.PNG", "성약", 0.8f, ShopItemType.CovenantBookmark),
      new ImageGameData("Resources/신비.PNG", "신비", 0.8f, ShopItemType.MysticMedal),
      new ImageGameData("Resources/85제장비.PNG", "85제장비", 0.94f, ShopItemType.Equipment85),
      new ImageGameData("Resources/85제장비2.PNG", "85제장비", 0.94f, ShopItemType.Equipment85),
    ];

    this.speechSynthesizer = CreateSpeechSynthesizer();
    if (this.speechSynthesizer is null)
    {
      this.soundCheckBox.Checked = false;
      this.soundCheckBox.Enabled = false;
    }
  }

  private bool IsAttached => this.gameWindow?.IsValid == true;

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
    this.gameWindow = null;
    this.automation = null;

    var window = GameWindow.TryAttach(this.shopScreenImage, out var message);
    this.label1.Text = message;
    if (window is null)
    {
      return;
    }

    this.gameWindow = window;
    this.automation = new ShopAutomation(
      window,
      this.catalog,
      this.refreshPopupImage,
      this.purchasePopupImage,
      this);
  }

  private async void startButton_Click(object sender, EventArgs e)
  {
    if (this.IsAttached is false || this.automation is null)
    {
      this.SetStatusText(@"초기화 먼저 해야 함");
      return;
    }

    if (this.isRunning)
    {
      this.SetStatusText(@"이미 실행 중");
      return;
    }

    // 실행 상태와 토큰은 UI 스레드에서 즉시 확정해야 연타/즉시 중지에 안전함
    var automation = this.automation;
    using var cts = new CancellationTokenSource();
    this.runCts = cts;

    try
    {
      this.SetRunningState(true);
      var settings = this.CreateSearchSettings();
      this.runTask = Task.Run(() => automation.RunAsync(settings, cts.Token));
      await this.runTask;
    }
    catch (Exception ex)
    {
      this.SetStatusText($"오류로 중지: {ex.Message}");
    }
    finally
    {
      this.runCts = null;
      this.SetRunningState(false);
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
    this.SetStatusText(@"진행 중인 동작을 마치고 종료합니다...");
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

  private void releaseTopButton_Click(object sender, EventArgs e)
  {
    if (this.IsAttached)
    {
      this.gameWindow!.ReleaseTopmost();
    }
  }

  private void mainPictureBox_Click(object sender, EventArgs e)
  {
    if (this.IsAttached is false || this.automation is null)
    {
      return;
    }

    // ImageFinder는 정적 전역 상태라 실행 중 동시 검색하면 결과가 섞임
    if (this.isRunning)
    {
      this.SetStatusText(@"[Debug] 실행 중에는 사용할 수 없음");
      return;
    }

    var result = this.automation.FindItems(this.CreateSearchSettings(), saveDebugImage: true);
    if (result.ScanStopped)
    {
      return;
    }

    if (result.Items.Count == 0)
    {
      this.SetStatusText(@"[Debug] 이미지 검색 결과 없음");
      return;
    }

    var text = string.Join(", ", result.Items.Select(item =>
      $"{item.Name}(Y:{item.BuyY}, {item.Similarity:0.00})"));
    this.SetStatusText($"[Debug] {text}");
  }

  void IShopReporter.Report(ShopStatus status)
  {
    var text = status.IncludeProgress
      ? $"{status.Message} {status.TrialCount} / {status.MaxTrialCount}{Environment.NewLine}"
        + $"신비 {status.MysticPurchaseCount}회 / 성약 {status.CovenantPurchaseCount}회"
      : status.Message;
    this.SetStatusText(text);
  }

  void IShopReporter.Announce(string text)
  {
    try
    {
      this.speechSynthesizer?.Speak(text);
    }
    catch (Exception)
    {
      // 음성 출력 실패는 탐색/구매 흐름을 막지 않음
    }
  }

  private void SetStatusText(string text)
  {
    this.RunOnUiThread(() => this.label2.Text = text);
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
}
