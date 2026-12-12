using BiSangRun.GameData;

namespace BiSangRun.Tests;

public class ShopItemRulesTests
{
  private const int YThreshold = 18;

  private static readonly SearchSettings AutoPurchase = new(300, IncludeEquipment85: true, Sound: false, AutoPurchase: true);
  private static readonly SearchSettings NotifyOnly = AutoPurchase with { AutoPurchase = false };

  private static FoundShopItem Item(ShopItemType type, int buyY, float similarity = 0.9f)
  {
    return new FoundShopItem(type, type.ToString(), similarity, 930, buyY);
  }

  [Fact]
  public void AddDeduplicated_SameSlot_KeepsHigherSimilarity()
  {
    var items = new List<FoundShopItem>();

    ShopItemRules.AddDeduplicated(items, Item(ShopItemType.CovenantBookmark, 200, 0.85f), YThreshold);
    ShopItemRules.AddDeduplicated(items, Item(ShopItemType.CovenantBookmark, 210, 0.95f), YThreshold);
    ShopItemRules.AddDeduplicated(items, Item(ShopItemType.CovenantBookmark, 205, 0.90f), YThreshold);

    var single = Assert.Single(items);
    Assert.Equal(0.95f, single.Similarity);
  }

  [Fact]
  public void AddDeduplicated_DifferentTypeOrFarApart_KeepsBoth()
  {
    var items = new List<FoundShopItem>();

    ShopItemRules.AddDeduplicated(items, Item(ShopItemType.CovenantBookmark, 200), YThreshold);
    ShopItemRules.AddDeduplicated(items, Item(ShopItemType.MysticMedal, 200), YThreshold);
    ShopItemRules.AddDeduplicated(items, Item(ShopItemType.CovenantBookmark, 200 + YThreshold + 1), YThreshold);

    Assert.Equal(3, items.Count);
  }

  [Fact]
  public void ShouldSearch_Equipment85_FollowsSetting()
  {
    Assert.True(ShopItemRules.ShouldSearch(ShopItemType.Equipment85, AutoPurchase));
    Assert.False(ShopItemRules.ShouldSearch(ShopItemType.Equipment85, AutoPurchase with { IncludeEquipment85 = false }));
    Assert.True(ShopItemRules.ShouldSearch(ShopItemType.CovenantBookmark, AutoPurchase with { IncludeEquipment85 = false }));
  }

  [Fact]
  public void Decide_NoItems_Continues()
  {
    var action = ShopItemRules.Decide([], AutoPurchase);

    Assert.Equal(ScanActionKind.Continue, action.Kind);
  }

  [Fact]
  public void Decide_NotifyOnly_NotifiesTopmostItem()
  {
    var action = ShopItemRules.Decide(
      [Item(ShopItemType.MysticMedal, 400), Item(ShopItemType.CovenantBookmark, 150)],
      NotifyOnly);

    Assert.Equal(ScanActionKind.NotifyAndStop, action.Kind);
    Assert.Equal(ShopItemType.CovenantBookmark, action.Item!.ItemType);
  }

  [Fact]
  public void Decide_AutoPurchase_BuysTopmostPurchasable()
  {
    var action = ShopItemRules.Decide(
      [Item(ShopItemType.MysticMedal, 400), Item(ShopItemType.CovenantBookmark, 250)],
      AutoPurchase);

    Assert.Equal(ScanActionKind.Purchase, action.Kind);
    Assert.Equal(250, action.Item!.BuyY);
  }

  [Fact]
  public void Decide_PurchasedType_IsNotBoughtAgainButOtherTypeIs()
  {
    // 성약을 산 뒤 성약이 또 보이면(스크롤로 위치가 바뀐 구매 완료 칸 포함) 다시 사지 않고, 신비는 산다
    var purchased = new HashSet<ShopItemType> { ShopItemType.CovenantBookmark };

    var action = ShopItemRules.Decide(
      [Item(ShopItemType.CovenantBookmark, 90), Item(ShopItemType.MysticMedal, 400)],
      AutoPurchase,
      purchased);

    Assert.Equal(ScanActionKind.Purchase, action.Kind);
    Assert.Equal(ShopItemType.MysticMedal, action.Item!.ItemType);
  }

  [Fact]
  public void Decide_OnlyPurchasedTypesLeft_Continues()
  {
    var purchased = new HashSet<ShopItemType> { ShopItemType.CovenantBookmark, ShopItemType.MysticMedal };

    var action = ShopItemRules.Decide(
      [Item(ShopItemType.CovenantBookmark, 90), Item(ShopItemType.MysticMedal, 300)],
      AutoPurchase,
      purchased);

    Assert.Equal(ScanActionKind.Continue, action.Kind);
  }

  [Fact]
  public void Decide_PurchasedTypes_DoNotHideEquipment85()
  {
    var purchased = new HashSet<ShopItemType> { ShopItemType.CovenantBookmark };

    var action = ShopItemRules.Decide(
      [Item(ShopItemType.CovenantBookmark, 90), Item(ShopItemType.Equipment85, 300)],
      AutoPurchase,
      purchased);

    Assert.Equal(ScanActionKind.NotifyAndStop, action.Kind);
    Assert.Equal(ShopItemType.Equipment85, action.Item!.ItemType);
  }

  [Fact]
  public void Decide_AutoPurchase_Equipment85TakesPriorityAndStops()
  {
    var action = ShopItemRules.Decide(
      [Item(ShopItemType.CovenantBookmark, 150), Item(ShopItemType.Equipment85, 400)],
      AutoPurchase);

    Assert.Equal(ScanActionKind.NotifyAndStop, action.Kind);
    Assert.Equal(ShopItemType.Equipment85, action.Item!.ItemType);
  }
}
