namespace BiSangRun.GameData;

/// <summary>
/// 검색 결과를 어떻게 다룰지 정하는 규칙. 화면/입력과 무관한 순수 로직.
/// </summary>
internal static class ShopItemRules
{
  public static bool ShouldSearch(ShopItemType itemType, SearchSettings settings)
  {
    return itemType != ShopItemType.Equipment85 || settings.IncludeEquipment85;
  }

  public static bool IsPurchasable(ShopItemType itemType)
  {
    return itemType switch
    {
      ShopItemType.CovenantBookmark => true,
      ShopItemType.MysticMedal => true,
      _ => false,
    };
  }

  /// <summary>
  /// 같은 종류이고 세로 위치가 threshold 이내면 같은 상점 칸으로 본다.
  /// </summary>
  public static bool IsSameSlot(FoundShopItem a, FoundShopItem b, int yThreshold)
  {
    return a.ItemType == b.ItemType && Math.Abs(a.BuyY - b.BuyY) <= yThreshold;
  }

  /// <summary>
  /// 같은 칸에 대한 중복 매칭은 유사도가 가장 높은 것 하나만 남긴다.
  /// </summary>
  public static void AddDeduplicated(List<FoundShopItem> items, FoundShopItem item, int yThreshold)
  {
    var sameItemIndex = items.FindIndex(existing => IsSameSlot(existing, item, yThreshold));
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

  /// <summary>
  /// 현재 화면의 검색 결과로 다음 행동을 정한다.
  /// 자동구매가 꺼져 있으면 무엇이든 발견 즉시 알림, 켜져 있으면 85제는 알림·성약/신비는 위에서부터 구매.
  /// </summary>
  /// <param name="purchasedTypes">
  /// 이번 새로고침에서 이미 구매한 종류. 성약·신비는 새로고침마다 종류별로 최대 1개만 나오므로,
  /// 산 뒤에 같은 종류가 또 보이면 구매 완료되어 흐려진 칸이 다시 매칭된 것이다. 구매 대상에서 뺀다.
  /// </param>
  public static ScanAction Decide(
    IReadOnlyList<FoundShopItem> items,
    SearchSettings settings,
    IReadOnlySet<ShopItemType>? purchasedTypes = null)
  {
    if (purchasedTypes is { Count: > 0 })
    {
      items = items.Where(item => purchasedTypes.Contains(item.ItemType) is false).ToList();
    }

    if (items.Count == 0)
    {
      return ScanAction.Continue;
    }

    var ordered = items.OrderBy(item => item.BuyY).ToList();
    if (settings.AutoPurchase is false)
    {
      return new ScanAction(ScanActionKind.NotifyAndStop, ordered[0]);
    }

    var equipment85 = ordered.FirstOrDefault(item => item.ItemType == ShopItemType.Equipment85);
    if (equipment85 is not null)
    {
      return new ScanAction(ScanActionKind.NotifyAndStop, equipment85);
    }

    var target = ordered.FirstOrDefault(item => IsPurchasable(item.ItemType));
    return target is null
      ? ScanAction.Continue
      : new ScanAction(ScanActionKind.Purchase, target);
  }
}
