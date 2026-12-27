namespace Bible2PPT.Services.ObsService;

/// <summary>
/// 사용자에게 그대로 보여줄 수 있는 구절 찾기 오류
/// </summary>
public class VerseLookupException : Exception
{
    public VerseLookupException(string message) : base(message)
    {
    }
}

public record BibleItem(int Id, string Name, string Source);

public record BibleList(List<BibleItem> Bibles, List<string> Errors);

/// <param name="Bibles">본문 순서와 같은 순서의 성경 이름</param>
public record LookupResult(List<string> Bibles, List<Passage> Passages);

public record Passage(string Book, List<PassageVerse> Verses);

/// <param name="Selected">입력한 범위에 포함된 절인지 여부 (앞뒤 절은 이어서 띄울 수 있도록 함께 보냄)</param>
/// <param name="Texts">성경별 본문. 해당 절이 없는 성경은 null</param>
public record PassageVerse(int Chapter, int Number, bool Selected, List<string?> Texts);

/// <summary>
/// 방송 화면에 띄운 내용
/// </summary>
public record OverlayContent
{
    public string Reference { get; init; } = "";
    public List<OverlayBlock> Blocks { get; init; } = new();
}

public record OverlayBlock(string Bible, List<OverlayVerse> Verses);

public record OverlayVerse(int Number, string Text);

public record OverlayStyle
{
    public string FontFamily { get; init; } = "Malgun Gothic";
    public int FontSize { get; init; } = 48;
    public string TextColor { get; init; } = "#ffffff";
    public string ReferenceColor { get; init; } = "#ffd873";
    public string OutlineColor { get; init; } = "#000000";

    /// <summary>
    /// 글자 외곽선 두께(px). 0이면 외곽선 없음
    /// </summary>
    public int OutlineWidth { get; init; }

    public string BoxColor { get; init; } = "#000000";
    public int BoxOpacity { get; init; } = 65;
    public string Align { get; init; } = "center";
    public int BottomMargin { get; init; } = 60;
    public bool ShowBibleName { get; init; }

    /// <summary>
    /// 배경 이미지 표시: none(끔), verse(자막이 나올 때만), always(항상)
    /// </summary>
    public string BackgroundMode { get; init; } = "none";

    /// <summary>
    /// 배경 이미지로 덮을 높이. 화면 아래쪽부터의 비율(%)이며 100이면 화면 전체
    /// </summary>
    public int BackgroundHeight { get; init; } = 30;

    /// <summary>
    /// 절을 바꿀 때의 효과: none, fade, dissolve, up, left
    /// </summary>
    public string Transition { get; init; } = "fade";

    /// <summary>
    /// 절을 바꿀 때의 효과 시간 (밀리초)
    /// </summary>
    public int TransitionTime { get; init; } = 350;
}

/// <param name="BackgroundVersion">배경 이미지를 바꾸면 달라지는 값. 이미지가 없으면 0</param>
public record OverlayState(bool Visible, OverlayContent? Content, OverlayStyle Style, long BackgroundVersion);
