namespace BiSangRun.Utility;

/// <summary>
/// 리소스 파일 경로와 로딩. 바로가기 "시작 위치"와 무관하게 실행 파일 폴더를 기준으로 한다.
/// </summary>
public static class AppResources
{
  private const string ResourceFolder = "Resources";

  public static string GetResourcePath(string fileName)
  {
    return Path.Combine(AppContext.BaseDirectory, ResourceFolder, fileName);
  }

  /// <summary>
  /// 실행 파일 폴더에 저장할 출력 파일 경로 (디버그·중지 화면 등)
  /// </summary>
  public static string GetOutputPath(string fileName)
  {
    return Path.Combine(AppContext.BaseDirectory, fileName);
  }

  /// <summary>
  /// 이미지를 메모리로 복사해 불러온다. Image.FromFile은 이미지가 해제될 때까지 파일을 잠근다.
  /// </summary>
  public static Bitmap LoadImage(string fileName)
  {
    using var image = Image.FromFile(GetResourcePath(fileName));
    return new Bitmap(image);
  }
}
