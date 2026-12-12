using BiSangRun.Utility;

namespace BiSangRun.Tests;

public class ImageDiffTests
{
  private static Bitmap Solid(Color color, int width = 40, int height = 30)
  {
    var bitmap = new Bitmap(width, height);
    using var graphics = Graphics.FromImage(bitmap);
    graphics.Clear(color);
    return bitmap;
  }

  [Fact]
  public void IdenticalImages_AreZero()
  {
    using var a = Solid(Color.FromArgb(10, 20, 30));
    using var b = Solid(Color.FromArgb(10, 20, 30));

    Assert.Equal(0, ImageDiff.MeanAbsoluteDifference(a, b));
  }

  [Fact]
  public void BlackAndWhite_AreMaximum()
  {
    using var black = Solid(Color.Black);
    using var white = Solid(Color.White);

    Assert.Equal(255, ImageDiff.MeanAbsoluteDifference(black, white), precision: 3);
  }

  [Fact]
  public void UniformShift_EqualsShiftAmount()
  {
    using var a = Solid(Color.FromArgb(100, 100, 100));
    using var b = Solid(Color.FromArgb(110, 90, 100));

    // 채널별 |10|, |10|, |0| 평균
    Assert.Equal(20.0 / 3, ImageDiff.MeanAbsoluteDifference(a, b), precision: 3);
  }

  [Fact]
  public void SameInstance_IsZero()
  {
    using var a = Solid(Color.Red);

    Assert.Equal(0, ImageDiff.MeanAbsoluteDifference(a, a));
  }

  [Fact]
  public void DifferentSizes_AreMaximum()
  {
    using var a = Solid(Color.Black, 40, 30);
    using var b = Solid(Color.Black, 41, 30);

    Assert.Equal(255, ImageDiff.MeanAbsoluteDifference(a, b));
  }
}
