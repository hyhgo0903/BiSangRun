namespace BiSangRun.Utility;

public static class Constants
{
  // 이 기준으로 좌표를 설정했음
  // 클릭 좌표(XSize/YSize, X/Y)는 클라이언트 영역 기준, 검색 영역(Region, ShopSearch*)은 GetWindowRect 기준
  public const int XWinSize = 1024;
  public const int YWinSize = 606;

  public const int RefreshXSize = 200;
  public const int RefreshYSize = 520;

  // 갱신 확인 팝업의 "확인" 버튼 중앙
  public const int DetermineXSize = 589;
  public const int DetermineYSize = 361;

  // 갱신 확인 팝업 문구("하늘석을 사용해 즉시 갱신하시겠습니까?")를 찾을 영역
  public static readonly Rectangle RefreshPopupTextRegion = new(336, 245, 352, 80);
  public const float RefreshPopupSimilarity = 0.85f;

  public const int ShopSearchLeft = 425;
  public const int ShopSearchTop = 75;
  public const int ShopBuyButtonRightPadding = 94;
  public static int ShopBuyButtonCenterX => XWinSize - ShopBuyButtonRightPadding;
  public static readonly Rectangle ShopListRegion = Rectangle.FromLTRB(ShopSearchLeft, ShopSearchTop, XWinSize, YWinSize);

  // 검색 영역(GetWindowRect 기준) 세로 좌표를 클릭 좌표(클라이언트 기준)로 바꿀 때 빼는 값 (제목 표시줄 높이)
  public const int WindowToClientOffsetY = 31;

  // 구입 버튼 중앙은 아이템 아이콘 중앙보다 이만큼 아래에 있음
  public const int ShopBuyButtonBelowIconY = 20;

  // 구매 확인 팝업 문구("해당 상품을 구입하시겠습니까?")를 찾을 영역과 "구매" 버튼 중앙
  public static readonly Rectangle PurchasePopupTextRegion = new(370, 180, 290, 75);
  public const float PurchasePopupSimilarity = 0.85f;
  public const int PurchaseConfirmX = 639;
  public const int PurchaseConfirmY = 400;
  public const int PurchaseSettleTimeoutMs = 3000;
  public const int PurchaseVerifyCount = 2;
  public const int PurchaseReverifyDelayMs = 1000;
  public const int MatchDeduplicateYThreshold = 18;
  public const int MaxPurchaseScanCount = 10;
  public const int MaxPurchaseFailCount = 2;

  // 게임이 프레임 단위로 입력을 읽으므로 Down 상태를 몇 프레임 유지해야 클릭이 씹히지 않음
  public const int ClickMoveDelayMs = 30;
  public const int ClickHoldMs = 60;

  // 클릭 후 기대한 화면이 나올 때까지 기다리는 시간과 재클릭 횟수
  public const int UiResponseTimeoutMs = 2000;
  public const int ClickRetryCount = 2;
  public const int ScreenPollIntervalMs = 150;

  // 상점 목록 변화 감지 (픽셀 평균 차이, 0~255)
  public const double ShopListChangedThreshold = 3.0;
  public const double ShopListStableThreshold = 1.5;
  public const int ShopListStableCount = 2;
  public const int RefreshMinSettleMs = 300;
  public const int RefreshSettleTimeoutMs = 4000;
  public const int ScrollSettleTimeoutMs = 2000;

  // 마우스 휠 아래로 (wParam 상위 16비트에 회전량)
  public const IntPtr WParam = (-400 & 0xFFFF) << 16;
}
