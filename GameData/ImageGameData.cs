using BiSangRun.Utility;

namespace BiSangRun.GameData;

internal enum ShopItemType
{
  CovenantBookmark,
  MysticMedal,
  Equipment85,
}

internal class ImageGameData(string fileName, string name, float similarity, ShopItemType itemType)
{
  public Image Image { get; } = AppResources.LoadImage(fileName);
  public string Name { get; } = name;
  public float Similarity { get; } = similarity;
  public ShopItemType ItemType { get; } = itemType;
}
