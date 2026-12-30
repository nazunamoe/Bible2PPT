using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Bible2PPT.Services.ObsService;

/// <param name="Name">CSS에 쓰는 글꼴 이름</param>
/// <param name="Label">사용자에게 보여줄 이름. 한글 이름이 있으면 한글 이름</param>
/// <param name="Hangul">한글을 표시할 수 있는 글꼴인지 여부</param>
public record FontItem(string Name, string Label, bool Hangul);

/// <summary>
/// Windows에 설치된 글꼴 목록. OBS의 브라우저도 DirectWrite로 글꼴을 찾으므로 같은 이름을 얻기 위해 DirectWrite를 사용한다.
/// (System.Drawing의 InstalledFontCollection에는 OTF 글꼴이 나오지 않음)
/// </summary>
public static class InstalledFonts
{
    public static List<FontItem> GetAll() => OperatingSystem.IsWindows() ? GetFromDirectWrite() : new List<FontItem>();

    [SupportedOSPlatform("windows")]
    private static List<FontItem> GetFromDirectWrite()
    {
        Marshal.ThrowExceptionForHR(DWriteCreateFactory(0, typeof(IDWriteFactory).GUID, out var factory));
        // 프로그램을 켠 뒤에 설치한 글꼴도 나오도록 변경 사항을 확인
        factory.GetSystemFontCollection(out var collection, true);

        var fonts = new List<FontItem>();
        var count = collection.GetFontFamilyCount();
        for (var i = 0u; i < count; i++)
        {
            try
            {
                collection.GetFontFamily(i, out var family);
                family.GetFamilyNames(out var names);
                var name = GetName(names, "en-us") ?? GetName(names, null);
                if (string.IsNullOrEmpty(name))
                {
                    continue;
                }
                family.GetFont(0, out var font);
                font.HasCharacter('가', out var hangul);
                fonts.Add(new FontItem(name, GetName(names, "ko-kr") ?? name, hangul));
            }
            // 손상된 글꼴이 있어도 나머지 글꼴은 고를 수 있어야 함
            catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException)
            {
            }
        }
        return fonts.OrderBy(font => font.Label, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <param name="locale">null이면 첫 번째 이름</param>
    [SupportedOSPlatform("windows")]
    private static string? GetName(IDWriteLocalizedStrings names, string? locale)
    {
        var index = 0u;
        if (locale is not null)
        {
            names.FindLocaleName(locale, out index, out var exists);
            if (!exists)
            {
                return null;
            }
        }
        else if (names.GetCount() == 0)
        {
            return null;
        }

        names.GetStringLength(index, out var length);
        var buffer = new char[length + 1];
        names.GetString(index, buffer, length + 1);
        return new string(buffer, 0, (int)length);
    }

    [DllImport("dwrite.dll", ExactSpelling = true)]
    private static extern int DWriteCreateFactory(int factoryType, in Guid iid, out IDWriteFactory factory);

    // 아래 인터페이스는 메서드 순서가 dwrite.h와 같아야 하며, 사용하는 메서드까지만 선언함

    [ComImport, Guid("b859ee5a-d838-4b5b-a2e8-1adc7d93db48"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDWriteFactory
    {
        void GetSystemFontCollection(out IDWriteFontCollection collection, [MarshalAs(UnmanagedType.Bool)] bool checkForUpdates);
    }

    [ComImport, Guid("a84cee02-3eea-4eee-a827-87c1a02a0fcc"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDWriteFontCollection
    {
        [PreserveSig]
        uint GetFontFamilyCount();
        void GetFontFamily(uint index, out IDWriteFontFamily family);
    }

    [ComImport, Guid("da20d8ef-812a-4c43-9802-62ec4abd7add"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDWriteFontFamily
    {
        void GetFontCollection(out IDWriteFontCollection collection);
        [PreserveSig]
        uint GetFontCount();
        void GetFont(uint index, out IDWriteFont font);
        void GetFamilyNames(out IDWriteLocalizedStrings names);
    }

    [ComImport, Guid("acd16696-8c14-4f5d-877e-fe3fc1d32737"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDWriteFont
    {
        void Unused_GetFontFamily();
        void Unused_GetWeight();
        void Unused_GetStretch();
        void Unused_GetStyle();
        void Unused_IsSymbolFont();
        void Unused_GetFaceNames();
        void Unused_GetInformationalStrings();
        void Unused_GetSimulations();
        void Unused_GetMetrics();
        void HasCharacter(uint character, [MarshalAs(UnmanagedType.Bool)] out bool exists);
    }

    [ComImport, Guid("08256209-099a-4b34-b86d-c22b110e7771"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDWriteLocalizedStrings
    {
        [PreserveSig]
        uint GetCount();
        void FindLocaleName([MarshalAs(UnmanagedType.LPWStr)] string locale, out uint index, [MarshalAs(UnmanagedType.Bool)] out bool exists);
        void Unused_GetLocaleNameLength();
        void Unused_GetLocaleName();
        void GetStringLength(uint index, out uint length);
        void GetString(uint index, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2)] char[] buffer, uint size);
    }
}
