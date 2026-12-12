using BiSangRun.Utility;

namespace BiSangRun.Tests;

public class ScreenSettleDetectorTests
{
  private static ScreenSettleDetector Create()
  {
    return new ScreenSettleDetector(changedThreshold: 3.0, stableThreshold: 1.5, requiredStableCount: 2);
  }

  [Fact]
  public void NewListThatStopsMoving_Settles()
  {
    var detector = Create();

    Assert.False(detector.Observe(diffFromBefore: 20, diffFromPrevious: null)); // 첫 캡처
    Assert.False(detector.Observe(20, 10)); // 아직 움직이는 중
    Assert.False(detector.Observe(20, 0.5)); // 안정 1회
    Assert.True(detector.Observe(20, 0.5)); // 안정 2회
  }

  [Fact]
  public void PopupFadingBackToOldList_NeverSettles()
  {
    var detector = Create();

    // 팝업 잔상으로 잠깐 다르다가 예전 목록으로 돌아와 멈춤: 기준과 같으므로 안정으로 치지 않아야 함
    Assert.False(detector.Observe(15, null));
    Assert.False(detector.Observe(8, 7));
    Assert.False(detector.Observe(0.2, 0.3));
    Assert.False(detector.Observe(0.1, 0.1));
    Assert.False(detector.Observe(0.1, 0.0));
  }

  [Fact]
  public void MovementResetsStableCount()
  {
    var detector = Create();

    detector.Observe(20, null);
    Assert.False(detector.Observe(20, 0.5)); // 안정 1회
    Assert.False(detector.Observe(20, 5)); // 다시 움직임 → 초기화
    Assert.False(detector.Observe(20, 0.5)); // 안정 1회
    Assert.True(detector.Observe(20, 0.5)); // 안정 2회
  }
}
