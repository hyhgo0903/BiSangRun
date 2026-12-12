using BiSangRun.Utility;
using ImageFinderNS;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace BiSangRun.Automation;

/// <summary>
/// 게임 창 핸들에 대한 Win32 조작(창 위치, 캡처, 마우스 입력)을 담당한다.
/// 클릭 좌표는 클라이언트 영역 기준, 캡처 영역은 GetWindowRect 기준.
/// </summary>
internal sealed class GameWindow
{
  private const string ProcessName = "EpicSeven";
  private const float ShopScreenSimilarity = 0.8f;

  private readonly IntPtr handle;
  private volatile bool invalidated;

  private GameWindow(IntPtr handle)
  {
    this.handle = handle;
  }

  /// <summary>
  /// 창 크기 변경/게임 종료가 감지되면 false. 다시 초기화해야 한다.
  /// </summary>
  public bool IsValid => this.invalidated is false;

  public void Invalidate()
  {
    this.invalidated = true;
  }

  /// <summary>
  /// 게임 창을 찾아 기준 크기로 맞추고 항상 위로 올린 뒤, 비밀상점 화면인지 확인한다.
  /// </summary>
  /// <returns>성공하면 GameWindow, 실패하면 null과 사유</returns>
  public static GameWindow? TryAttach(Image shopScreenImage, out string message)
  {
    var processes = Process.GetProcessesByName(ProcessName);
    IntPtr window;
    try
    {
      if (processes.Length != 1)
      {
        message = processes.Length == 0
          ? @"프로세스 검색실패"
          : @"게임 프로세스가 여러 개 실행 중";
        return null;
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
      message = @"게임 창을 찾을 수 없음 (최소화 상태인지 확인)";
      return null;
    }

    var gameWindow = new GameWindow(window);
    NativeMethods.SetWindowPos(
      window,
      NativeMethods.HWndTopmost,
      0,
      0,
      Constants.XWinSize,
      Constants.YWinSize,
      NativeMethods.NoMove);

    // 크기 변경이 실제로 적용됐는지와 무관하게 실제 창 영역 전체에서 확인
    var isShopScreen = false;
    if (NativeMethods.GetWindowRect(window, out var rect))
    {
      var windowRegion = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
      if (windowRegion.Width > 0 && windowRegion.Height > 0)
      {
        using var screenshot = ImageFinder.MakeScreenshot(windowRegion);
        ImageFinder.SetSource(screenshot);
        isShopScreen = ImageFinder.Find(shopScreenImage, ShopScreenSimilarity).Count > 0;
      }
    }

    if (isShopScreen is false)
    {
      // 실패 시 항상 위 상태를 남기지 않음
      gameWindow.ReleaseTopmost();
      message = @"초기화 실패. 비밀상점 화면이 아님";
      return null;
    }

    message = @"초기화 완료. 비밀상점 창 크기를 바꾸면 안 됨 (다시 초기화 필요)";
    return gameWindow;
  }

  public void ReleaseTopmost()
  {
    NativeMethods.SetWindowPos(
      this.handle,
      NativeMethods.HWndNoTopmost,
      0,
      0,
      0,
      0,
      NativeMethods.NoMove | NativeMethods.NoSize);
  }

  public bool IsSizeValid()
  {
    NativeMethods.GetWindowRect(this.handle, out var rect);
    return (rect.Right - rect.Left == Constants.XWinSize) && (rect.Bottom - rect.Top == Constants.YWinSize);
  }

  /// <summary>
  /// GetWindowRect 기준 상대 영역을 캡처한다.
  /// </summary>
  public Bitmap Capture(Rectangle windowRelative)
  {
    if (NativeMethods.GetWindowRect(this.handle, out var rect) is false)
    {
      // 게임이 종료된 경우: 엉뚱한 화면을 캡처하지 않도록 중지
      this.Invalidate();
      throw new InvalidOperationException("게임 창을 찾을 수 없음. 다시 초기화 필요");
    }

    var screenRegion = new Rectangle(
      rect.Left + windowRelative.X,
      rect.Top + windowRelative.Y,
      windowRelative.Width,
      windowRelative.Height);
    return ImageFinder.MakeScreenshot(screenRegion);
  }

  /// <summary>
  /// 게임은 프레임 단위로 입력을 읽기 때문에 Down/Up이 같은 프레임에 들어가면 클릭이 무시된다.
  /// 비동기 PostMessage로 보내고 Down 상태를 몇 프레임 유지한다.
  /// </summary>
  public async Task ClickAsync(int x, int y, CancellationToken ct)
  {
    IntPtr lParam = (y << 16) | (x & 0xFFFF);
    NativeMethods.PostMessage(this.handle, NativeMethods.WmMouseMove, IntPtr.Zero, lParam);
    await Task.Delay(Constants.ClickMoveDelayMs, ct);

    NativeMethods.PostMessage(this.handle, NativeMethods.WmLButtonDown, NativeMethods.MkLButton, lParam);
    try
    {
      await Task.Delay(Constants.ClickHoldMs, ct);
    }
    finally
    {
      // 취소되더라도 버튼이 눌린 상태로 남지 않게 항상 Up을 보냄
      NativeMethods.PostMessage(this.handle, NativeMethods.WmLButtonUp, IntPtr.Zero, lParam);
    }
  }

  public void ScrollDown()
  {
    NativeMethods.PostMessage(this.handle, NativeMethods.WmMouseWheel, Constants.WParam, IntPtr.Zero);
  }

  private static class NativeMethods
  {
    public const int WmMouseMove = 0x0200;
    public const int WmLButtonDown = 0x0201;
    public const int WmLButtonUp = 0x0202;
    public const int WmMouseWheel = 0x020A;
    public const IntPtr MkLButton = 0x0001;

    public const IntPtr HWndTopmost = -1;
    public const IntPtr HWndNoTopmost = -2;
    public const uint NoSize = 0x0001;
    public const uint NoMove = 0x0002;

    [DllImport("user32.dll")]
    public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hWnd, out Rect lpRect);

    [DllImport("user32.dll")]
    public static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
  }
}
