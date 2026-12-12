using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace BiSangRun.Utility;

public static class ImageDiff
{
  /// <summary>
  /// 두 이미지의 채널별 평균 픽셀 차이(0~255). step 간격으로 샘플링하며, 크기가 다르면 255를 반환한다.
  /// </summary>
  /// <remarks>
  /// 짧은 주기로 반복 호출되므로 이미지 전체를 복사하지 않고 샘플링하는 줄만 작은 버퍼로 읽는다.
  /// (전체 복사는 85KB를 넘는 배열이 되어 대형 개체 힙에 쌓이고, 전체 GC 전까지 메모리가 크게 부푼다)
  /// </remarks>
  public static double MeanAbsoluteDifference(Bitmap a, Bitmap b, int step = 4)
  {
    if (ReferenceEquals(a, b))
    {
      return 0;
    }

    if (a.Size != b.Size)
    {
      return 255;
    }

    var rect = new Rectangle(Point.Empty, a.Size);
    var dataA = a.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
    try
    {
      var dataB = b.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
      try
      {
        var rowBytes = a.Width * 4;
        var rowA = new byte[rowBytes];
        var rowB = new byte[rowBytes];

        long sum = 0;
        long count = 0;
        for (var y = 0; y < a.Height; y += step)
        {
          Marshal.Copy(dataA.Scan0 + (y * dataA.Stride), rowA, 0, rowBytes);
          Marshal.Copy(dataB.Scan0 + (y * dataB.Stride), rowB, 0, rowBytes);

          for (var x = 0; x < a.Width; x += step)
          {
            var i = x * 4;
            sum += Math.Abs(rowA[i] - rowB[i])
              + Math.Abs(rowA[i + 1] - rowB[i + 1])
              + Math.Abs(rowA[i + 2] - rowB[i + 2]);
            count += 3;
          }
        }

        return count == 0 ? 0 : (double)sum / count;
      }
      finally
      {
        b.UnlockBits(dataB);
      }
    }
    finally
    {
      a.UnlockBits(dataA);
    }
  }
}
