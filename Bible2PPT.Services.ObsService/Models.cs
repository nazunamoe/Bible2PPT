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
    /// <summary>
    /// 본문 글꼴
    /// </summary>
    public string FontFamily { get; init; } = "Malgun Gothic";

    /// <summary>
    /// 장절 글꼴. 비어 있으면 본문과 같음
    /// </summary>
    public string ReferenceFont { get; init; } = "";

    /// <summary>
    /// 번역본 이름 글꼴. 비어 있으면 본문과 같음
    /// </summary>
    public string BibleNameFont { get; init; } = "";

    /// <summary>
    /// 번역본 이름 글자 크기(px). 이 설정이 없던 버전의 설정 파일은 0이며 <see cref="Upgrade"/>에서 채움
    /// </summary>
    public int BibleNameSize { get; init; }

    public int FontSize { get; init; } = 48;

    /// <summary>
    /// 장절 글자 크기(px). 이 설정이 없던 버전의 설정 파일은 0이며 <see cref="Upgrade"/>에서 채움
    /// </summary>
    public int ReferenceSize { get; init; }

    public string TextColor { get; init; } = "#ffffff";
    public string ReferenceColor { get; init; } = "#ffd873";
    public string OutlineColor { get; init; } = "#000000";

    /// <summary>
    /// 글자 외곽선 두께(px). 0이면 외곽선 없음
    /// </summary>
    public int OutlineWidth { get; init; }

    /// <summary>
    /// 한 화면에 표시할 번역본별 최대 줄 수. 넘으면 여러 장으로 나눔. 0이면 제한 없음
    /// </summary>
    public int MaxLines { get; init; }

    /// <summary>
    /// 본문이 정해진 높이를 넘을 때: shrink(글자를 줄임), split(글자 크기를 유지하고 여러 장으로 나눔)
    /// </summary>
    public string Overflow { get; init; } = "shrink";

    public string BoxColor { get; init; } = "#000000";
    public int BoxOpacity { get; init; } = 65;
    public string Align { get; init; } = "center";

    /// <summary>
    /// 세로 정렬: top, middle, bottom. 배경 이미지를 쓰면 이미지 안에서, 아니면 화면 전체에서 정렬
    /// </summary>
    public string VerticalAlign { get; init; } = "bottom";

    /// <summary>
    /// 상단 정렬일 때의 여백(px)
    /// </summary>
    public int TopMargin { get; init; } = 60;

    /// <summary>
    /// 하단 정렬일 때의 여백(px)
    /// </summary>
    public int BottomMargin { get; init; } = 60;

    /// <summary>
    /// 이전 버전의 설정. <see cref="BibleNamePosition"/>으로 대체됨
    /// </summary>
    public bool ShowBibleName { get; init; }

    /// <summary>
    /// 번역본 이름의 위치: none(표시 안 함), inline(본문 뒤), top-left, top-right, bottom-left, bottom-right
    /// </summary>
    public string BibleNamePosition { get; init; } = "";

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

    /// <summary>
    /// 자막이 나타날 때의 효과: none, fade, rise(살짝 떠오르기), slide(화면 아래에서), left(화면 옆에서), zoom
    /// </summary>
    public string ShowEffect { get; init; } = "rise";

    /// <summary>
    /// 자막이 사라질 때의 효과. 값은 <see cref="ShowEffect"/>와 같음
    /// </summary>
    public string HideEffect { get; init; } = "rise";

    /// <summary>
    /// 자막이 나타나고 사라지는 시간 (밀리초)
    /// </summary>
    public int ShowHideTime { get; init; } = 350;

    /// <summary>
    /// 이전 버전에서 저장한 설정에 없는 값을 이전과 같은 모양이 되도록 채운다.
    /// </summary>
    public OverlayStyle Upgrade() => this with
    {
        ReferenceSize = ReferenceSize > 0 ? ReferenceSize : (int)Math.Round(FontSize * 0.68),
        BibleNameSize = BibleNameSize > 0 ? BibleNameSize : (int)Math.Round(FontSize * 0.6),
        BibleNamePosition = BibleNamePosition is { Length: > 0 } ? BibleNamePosition : ShowBibleName ? "inline" : "none",
    };
}

/// <param name="BackgroundVersion">배경 이미지를 바꾸면 달라지는 값. 이미지가 없으면 0</param>
public record OverlayState(bool Visible, OverlayContent? Content, OverlayStyle Style, long BackgroundVersion)
{
    /// <summary>
    /// 구절을 띄울 때마다 달라지는 값
    /// </summary>
    public long ContentId { get; init; }

    /// <summary>
    /// 여러 장으로 나눈 구절에서 현재 장(0부터). 장 수를 아직 모르는 상태에서 마지막 장을 띄우면 -1
    /// </summary>
    public int Page { get; init; }

    /// <summary>
    /// 줄 바꿈 위치는 자막 화면만 알 수 있으므로 자막 화면이 계산해서 알려준 값
    /// </summary>
    public int PageCount { get; init; } = 1;

    /// <summary>
    /// 나누기 전 본문의 줄 수 (번역본이 여러 개면 가장 긴 것). 자막 화면이 알려준 값
    /// </summary>
    public int LineCount { get; init; }

    /// <summary>
    /// 조작 화면이 자막 화면과 같은 위치에서 줄을 나눌 수 있도록 자막 화면이 알려준 크기
    /// </summary>
    public OverlaySize Size { get; init; } = new(1920, 1080, 0);

    /// <summary>
    /// 연결된 자막 화면의 수
    /// </summary>
    public int Overlays { get; init; }

    /// <summary>
    /// 프로그램을 업데이트하면 달라지는 값. 열려 있던 페이지가 새로 고침할 때를 알 수 있음
    /// </summary>
    public string Version { get; } = typeof(OverlayState).Assembly.ManifestModule.ModuleVersionId.ToString("N");
}

/// <param name="BoxWidth">자막 상자의 너비. 모르면 0</param>
public record OverlaySize(int Width, int Height, int BoxWidth);

/// <param name="Step">다음 장은 1, 이전 장은 -1</param>
public record PageStep(int Step);

public record PageReport(long ContentId, int Count, int Lines, OverlaySize Size);
