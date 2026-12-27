using System.Text.RegularExpressions;
using Bible2PPT.Bibles;
using Bible2PPT.Services.BibleIndexService;
using Bible2PPT.Sources;
using BibleStore = Bible2PPT.Services.BibleService.BibleService;
using BookIndex = Bible2PPT.Services.BibleIndexService.BibleIndexService;

namespace Bible2PPT.Services.ObsService;

/// <summary>
/// 입력한 구절을 해석해서 자막으로 띄울 본문을 찾는다. 파워포인트는 사용하지 않는다.
/// </summary>
public class VerseLookupService
{
    // 책 이름만 입력했을 때 책 전체를 성경 소스에 요청하지 않도록 제한
    private const int MaxChaptersPerQuery = 3;
    private const int MaxQueries = 10;
    private const int MaxBibles = 2;

    private readonly BibleStore _bibleService;
    private readonly BookIndex _bibleIndexService;
    private readonly VerseQueryParser _verseQueryParser;

    // 같은 장을 동시에 받아오면 캐시에 중복으로 저장되므로 한 번에 하나씩 처리
    private readonly SemaphoreSlim _lock = new(1, 1);
    private List<(string Name, string Abbreviation)>? _bookNames;

    public VerseLookupService(BibleStore bibleService, BookIndex bibleIndexService, VerseQueryParser verseQueryParser)
    {
        _bibleService = bibleService;
        _bibleIndexService = bibleIndexService;
        _verseQueryParser = verseQueryParser;
    }

    public async Task<BibleList> GetBiblesAsync()
    {
        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            var bibles = new List<BibleItem>();
            var errors = new List<string>();
            foreach (var source in BibleSource.AvailableSources)
            {
                try
                {
                    var items = await _bibleService.GetBiblesAsync(source).ConfigureAwait(false);
                    bibles.AddRange(items.Select(bible => new BibleItem(bible.Id, bible.Name, source.Name)));
                }
                // 한 소스가 응답하지 않아도 나머지 성경은 쓸 수 있어야 함
                catch (Exception ex)
                {
                    errors.Add($"{source.Name}의 성경 목록을 가져오지 못했습니다: {ex.Message}");
                }
            }
            return new BibleList(bibles, errors);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<LookupResult> FindAsync(IReadOnlyList<int> bibleIds, string queryString)
    {
        if (bibleIds.Count is 0 or > MaxBibles)
        {
            throw new VerseLookupException($"성경을 1개에서 {MaxBibles}개까지 고르세요.");
        }

        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            var queries = Parse(queryString);
            var bibles = bibleIds
                .Select(id => _bibleService.FindBible(id) is { Source: not null } bible
                    ? bible
                    : throw new VerseLookupException("고른 성경을 찾을 수 없습니다. 성경을 다시 고르세요."))
                .ToList();

            var passages = new List<Passage>();
            foreach (var query in queries)
            {
                // 구절 하나를 찾으면 앞뒤 절을 이어서 띄울 수 있도록 장 전체를 보내고,
                // 여러 구절을 찾으면 입력한 구절만 순서대로 보냄
                passages.Add(await FindPassageAsync(bibles, query, wholeChapter: queries.Count == 1).ConfigureAwait(false));
            }
            return new LookupResult(bibles.Select(bible => bible.Name).ToList(), passages);
        }
        finally
        {
            _lock.Release();
        }
    }

    private List<VerseQuery> Parse(string queryString)
    {
        var normalized = Normalize(queryString);
        if (normalized.Length == 0)
        {
            throw new VerseLookupException("구절을 입력하세요. 예) 요 3:16");
        }

        List<VerseQuery> queries;
        try
        {
            queries = _verseQueryParser.ParseVerseQueries(normalized).ToList();
        }
        catch (InvalidOperationException)
        {
            throw new VerseLookupException($"구절을 해석할 수 없습니다: {queryString.Trim()}");
        }

        if (queries.Count > MaxQueries)
        {
            throw new VerseLookupException($"구절은 한 번에 {MaxQueries}개까지 찾을 수 있습니다.");
        }
        foreach (var query in queries)
        {
            if (query.EndChapterNumber is not int end)
            {
                throw new VerseLookupException("장 번호도 입력하세요. 예) 요 3:16");
            }
            if (end - query.StartChapterNumber >= MaxChaptersPerQuery)
            {
                throw new VerseLookupException($"한 번에 {MaxChaptersPerQuery}장까지 찾을 수 있습니다.");
            }
        }
        return queries;
    }

    /// <summary>
    /// "요한복음 3장 16절~18절"처럼 입력해도 PPT 구절 입력 형식("요 3:16-18")으로 바꾼다.
    /// </summary>
    private string Normalize(string queryString)
    {
        var s = queryString.Trim().Replace('：', ':');
        s = Regex.Replace(s, @"\s*[~∼～–—]\s*", "-");
        // 시편은 "편"으로 읽음
        s = Regex.Replace(s, @"([0-9]+)\s*[장편]\s*(?=[0-9])", "$1:");
        s = Regex.Replace(s, @"([0-9]+)\s*[장편절]", "$1");
        s = Regex.Replace(s, @"(?<=[0-9])\s*([:-])\s*(?=[0-9])", "$1");
        s = Regex.Replace(s, @"[\s,]+", " ").Trim();

        _bookNames ??= LoadBookNames();
        var tokens = s.Split(' ').Select(token =>
        {
            foreach (var (name, abbreviation) in _bookNames)
            {
                // 책 이름 뒤에는 장 번호만 올 수 있음
                if (token.StartsWith(name, StringComparison.OrdinalIgnoreCase)
                    && (token.Length == name.Length || char.IsAsciiDigit(token[name.Length])))
                {
                    return abbreviation + token[name.Length..];
                }
            }
            return token;
        });
        return string.Join(" ", tokens);
    }

    private List<(string Name, string Abbreviation)> LoadBookNames()
    {
        const string language = BookIndex.DefaultLanguageCode;
        var names = new List<(string, string)>();
        foreach (var key in Enum.GetValues<BookKey>())
        {
            if (_bibleIndexService.FindBookName(key, language) is string name)
            {
                names.Add((name, _bibleIndexService.GetBookAbbreviation(key, language)));
            }
        }
        return names;
    }

    private async Task<Passage> FindPassageAsync(List<Bible> bibles, VerseQuery query, bool wholeChapter)
    {
        string? bookName = null;
        // 번역본마다 없는 절이 있으므로 장, 절 번호를 기준으로 맞춤
        var verses = new SortedDictionary<(int Chapter, int Verse), string?[]>();

        for (var i = 0; i < bibles.Count; i++)
        {
            var books = await _bibleService.GetBooksAsync(bibles[i]).ConfigureAwait(false);
            // 구약이나 신약만 있는 성경도 있음
            if (books.FirstOrDefault(x => x.Key == query.BookKey) is not Book book)
            {
                continue;
            }
            bookName ??= book.NameInfo;

            var chapters = await _bibleService.GetChaptersAsync(book).ConfigureAwait(false);
            foreach (var chapter in chapters.Where(x => x.Number >= query.StartChapterNumber && x.Number <= query.EndChapterNumber))
            {
                foreach (var verse in await _bibleService.GetVersesAsync(chapter).ConfigureAwait(false))
                {
                    var key = (chapter.Number, verse.Number);
                    if (!verses.TryGetValue(key, out var texts))
                    {
                        verses[key] = texts = new string?[bibles.Count];
                    }
                    texts[i] = verse.Text;
                }
            }
        }

        if (bookName is null)
        {
            throw new VerseLookupException("고른 성경에 없는 책입니다.");
        }

        var result = verses
            .Select(x => new PassageVerse(x.Key.Chapter, x.Key.Verse, IsSelected(query, x.Key), x.Value.ToList()))
            .Where(x => wholeChapter || x.Selected)
            .ToList();
        if (!result.Any(x => x.Selected))
        {
            throw new VerseLookupException($"{bookName}에 없는 구절입니다.");
        }
        return new Passage(bookName, result);
    }

    private static bool IsSelected(VerseQuery query, (int Chapter, int Verse) key) =>
        key.CompareTo((query.StartChapterNumber, query.StartVerseNumber)) >= 0
        && key.CompareTo((query.EndChapterNumber!.Value, query.EndVerseNumber ?? int.MaxValue)) <= 0;
}
