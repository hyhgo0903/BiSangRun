using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace BiSangRun.Utility;

public static class ImageDiff
{
  /// <summary>
  /// 두 이미지의 채널별 평균 픽셀 차이(0~255). step 간격으로 샘플링하며, 크기가 다르면 255를 반환한다.
  /// </summary>
  public static double MeanAbsoluteDifference(Bitmap a, Bitmap b, int step = 4)
  {
    if (a.Size != b.Size)
    {
      return 255;
    }

    var pixelsA = ReadPixels(a, out var stride);
    var pixelsB = ReadPixels(b, out _);

    long sum = 0;
    long count = 0;
    for (var y = 0; y < a.Height; y += step)
    {
      var rowOffset = y * stride;
      for (var x = 0; x < a.Width; x += step)
      {
        var i = rowOffset + (x * 4);
        sum += Math.Abs(pixelsA[i] - pixelsB[i])
          + Math.Abs(pixelsA[i + 1] - pixelsB[i + 1])
          + Math.Abs(pixelsA[i + 2] - pixelsB[i + 2]);
        count += 3;
      }
    }

    return count == 0 ? 0 : (double)sum / count;
  }

  private static byte[] ReadPixels(Bitmap bitmap, out int stride)
  {
    var rect = new Rectangle(Point.Empty, bitmap.Size);
    var data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
    try
    {
      stride = Math.Abs(data.Stride);
      var buffer = new byte[stride * bitmap.Height];
      Marshal.Copy(data.Scan0, buffer, 0, buffer.Length);
      return buffer;
    }
    finally
    {
      bitmap.UnlockBits(data);
    }
  }
}
