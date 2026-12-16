using System;
using System.IO;
using System.Xml;

namespace MarkdownSeek.Infrastructure.Localization
{
    /// <summary>
    /// Notepad++ 자체의 화면 언어. 언어 설정이 "자동"이면 이것을 따른다(Notepad++ 메뉴가 영어면 플러그인도 영어).
    ///
    /// Notepad++는 고른 언어 파일을 설정 폴더(%APPDATA%\Notepad++ 또는 포터블 폴더)에 nativeLang.xml로 복사해 둔다.
    /// 파일이 없으면 기본값인 영어다. NPPM_GETNATIVELANGFILENAME은 8.7부터 있어서 쓰지 않는다.
    /// </summary>
    public static class NppLanguage
    {
        public const string FileName = "nativeLang.xml";

        /// <summary>
        /// 플러그인 설정 폴더(...\plugins\Config\MarkdownSeek)에서 Notepad++ 설정 폴더를 찾아 언어를 읽는다.
        /// "ko" 또는 "en". 알 수 없으면 null(그때는 Windows 표시 언어를 따른다).
        /// </summary>
        public static string FromPluginConfigDirectory(string pluginConfigDirectory)
        {
            try
            {
                // MarkdownSeek → Config → plugins → Notepad++ 설정 폴더
                DirectoryInfo config = new DirectoryInfo(pluginConfigDirectory);
                DirectoryInfo settings = config.Parent?.Parent?.Parent;
                return settings == null ? null : FromSettingsDirectory(settings.FullName);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException)
            {
                return null;
            }
        }

        /// <summary>Notepad++ 설정 폴더의 nativeLang.xml. 없으면 영어, 읽지 못하면 null.</summary>
        public static string FromSettingsDirectory(string settingsDirectory)
        {
            string path = Path.Combine(settingsDirectory, FileName);
            if (!File.Exists(path)) return UiText.EnglishCode;

            try
            {
                using (XmlReader reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, IgnoreComments = true }))
                {
                    while (reader.Read())
                    {
                        if (reader.NodeType != XmlNodeType.Element || reader.Name != "Native-Langue") continue;
                        string file = reader.GetAttribute("filename") ?? "";
                        string name = reader.GetAttribute("name") ?? "";
                        bool korean = file.StartsWith("korean", StringComparison.OrdinalIgnoreCase) || name == "한국어";
                        return korean ? UiText.Korean : UiText.EnglishCode;
                    }
                }
                return null;
            }
            catch (Exception ex) when (ex is XmlException || ex is IOException || ex is UnauthorizedAccessException)
            {
                return null;
            }
        }
    }
}
