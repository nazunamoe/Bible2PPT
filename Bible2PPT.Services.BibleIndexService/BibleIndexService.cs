using Microsoft.EntityFrameworkCore;

namespace Bible2PPT.Services.BibleIndexService;

public class BibleIndexService
{
    /// <summary>
    /// 책 정보가 없는 언어의 성경에서 사용할 언어
    /// </summary>
    public const string DefaultLanguageCode = "ko";

    private readonly IDbContextFactory<BibleIndexContext> _dbFactory;

    /// <summary>
    /// 메모리에 올린 책 정보
    /// </summary>
    /// <remarks>
    /// 책 정보는 마이그레이션의 시드 데이터로만 정해지므로 처음 사용할 때 한 번만 DB에서 읽는다.
    /// 구절을 해석할 때는 약자 후보마다, 책 목록을 가져올 때는 책마다 조회하므로 매번 DB를 조회하면 느리다.
    /// 읽다가 실패하면 다음 호출에서 다시 읽도록 예외는 기억하지 않는다.
    /// </remarks>
    private readonly Lazy<BookInfoLookup> _lookup;

    public BibleIndexService(IDbContextFactory<BibleIndexContext> dbFactory)
    {
        _dbFactory = dbFactory;
        _lookup = new Lazy<BookInfoLookup>(LoadLookup, LazyThreadSafetyMode.PublicationOnly);
    }

    private BookInfoLookup Lookup => _lookup.Value;

    public BookInfo GetBookInfo(BookKey key, string languageCode) =>
        Lookup.GetByBook(key, languageCode).First();

    /// <summary>
    /// 성경 언어의 책 이름을 찾는다. 해당 언어의 책 정보가 없으면 null을 반환한다.
    /// </summary>
    /// <remarks>
    /// 책 이름은 성경 소스가 제공하는 이름으로 대신할 수 있으므로 다른 언어로 대체하지 않는다.
    /// </remarks>
    public string? FindBookName(BookKey key, string languageCode) =>
        Lookup.GetByBook(key, languageCode)
            .Where(x => x.Kind == BookInfoKind.Name)
            .Select(x => x.Value)
            .FirstOrDefault();

    public string GetBookAbbreviation(BookKey key, string languageCode)
    {
        var candidates = Lookup.GetByBook(key, languageCode);
        if (candidates.Count == 0)
        {
            // 구절 입력 칸에 넣는 약자는 해석할 수 있어야 하므로 기본 언어의 약자를 사용
            candidates = Lookup.GetByBook(key, DefaultLanguageCode);
        }

        return candidates.First(x => x.Kind == BookInfoKind.Abbreviation).Value;
    }

    public BookInfo? FindBookInfoExactAbbreviation(string abbr)
    {
        // 영어, 스페인어 약자는 대소문자를 구분하지 않음 (예: john3:16)
        var infos = Lookup.GetByAbbreviation(abbr.ToLowerInvariant());
        if (infos.Select(x => x.Key).Distinct().Count() != 1)
        {
            return null;
        }

        return infos[0];
    }

    private BookInfoLookup LoadLookup()
    {
        using var db = _dbFactory.CreateDbContext();
        return new BookInfoLookup(db.BookInfos.AsNoTracking().ToList());
    }

    /// <summary>
    /// 책과 언어, 약자로 책 정보를 찾는 읽기 전용 색인
    /// </summary>
    private sealed class BookInfoLookup
    {
        private readonly Dictionary<(BookKey Key, string LanguageCode), List<BookInfo>> _byBook;
        private readonly Dictionary<string, List<BookInfo>> _byLowerAbbreviation;

        public BookInfoLookup(IEnumerable<BookInfo> bookInfos)
        {
            // 같은 책과 언어에 여러 번역본의 정보가 있으면 대표 정보를 먼저 쓰고,
            // 대표 정보가 없으면 DB에서 조회할 때처럼 기본 키(책, 종류, 언어, 번역본) 순서를 따름
            var ordered = bookInfos
                .OrderByDescending(x => x.IsPrimary)
                .ThenBy(x => x.Key)
                .ThenBy(x => x.Kind)
                .ThenBy(x => x.LanguageCode, StringComparer.Ordinal)
                .ThenBy(x => x.Version, StringComparer.Ordinal)
                .ToList();

            _byBook = ordered
                .GroupBy(x => (x.Key, x.LanguageCode))
                .ToDictionary(g => g.Key, g => g.ToList());
            _byLowerAbbreviation = ordered
                .Where(x => x.Kind == BookInfoKind.Abbreviation)
                .GroupBy(x => x.Value.ToLowerInvariant(), StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        }

        public IReadOnlyList<BookInfo> GetByBook(BookKey key, string languageCode) =>
            _byBook.TryGetValue((key, languageCode), out var infos) ? infos : Array.Empty<BookInfo>();

        public IReadOnlyList<BookInfo> GetByAbbreviation(string lowerAbbreviation) =>
            _byLowerAbbreviation.TryGetValue(lowerAbbreviation, out var infos) ? infos : Array.Empty<BookInfo>();
    }
}
