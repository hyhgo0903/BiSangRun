namespace BiSangRun.GameData;

internal sealed record SearchSettings(
  decimal MaxTrialCount,
  bool IncludeEquipment85,
  bool Sound,
  bool AutoPurchase);

/// <summary>
/// 화면에서 찾은 상점 아이템. BuyX/BuyY는 해당 줄의 구입 버튼 클릭 좌표.
/// </summary>
internal sealed record FoundShopItem(
  ShopItemType ItemType,
  string Name,
  float Similarity,
  int BuyX,
  int BuyY);

internal enum ScanActionKind
{
  /// <summary>살 것도 알릴 것도 없음: 다음 단계로 진행</summary>
  Continue,

  /// <summary>사용자에게 알리고 탐색 종료</summary>
  NotifyAndStop,

  /// <summary>구매 시도</summary>
  Purchase,
}

internal sealed record ScanAction(ScanActionKind Kind, FoundShopItem? Item)
{
  public static ScanAction Continue { get; } = new(ScanActionKind.Continue, null);
}
