namespace BiSangRun.Utility;

/// <summary>
/// 연속 캡처의 픽셀 차이를 받아 "기준 화면과 다르면서 더 이상 움직이지 않는" 상태가
/// 연속으로 유지되는지 판정한다. 팝업이 사라지며 예전 화면이 다시 드러나는 경우는 기준과 같으므로 안정으로 치지 않는다.
/// </summary>
public sealed class ScreenSettleDetector(double changedThreshold, double stableThreshold, int requiredStableCount)
{
  private int stableCount;

  /// <param name="diffFromBefore">기준 화면과 현재 캡처의 차이</param>
  /// <param name="diffFromPrevious">직전 캡처와 현재 캡처의 차이. 첫 캡처면 null</param>
  /// <returns>안정화되었으면 true</returns>
  public bool Observe(double diffFromBefore, double? diffFromPrevious)
  {
    var isDifferentFromBefore = diffFromBefore >= changedThreshold;
    var isStable = diffFromPrevious is not null && diffFromPrevious <= stableThreshold;

    this.stableCount = isDifferentFromBefore && isStable ? this.stableCount + 1 : 0;
    return this.stableCount >= requiredStableCount;
  }
}
