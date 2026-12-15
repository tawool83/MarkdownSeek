using System.IO;

namespace AIMarkdownPlusPlus.Infrastructure.Hosting
{
    /// <summary>
    /// Markdown 문법 예시 문서. 플러그인 폴더(assets\samples)의 원본을 설정 폴더(samples\)에 복사해 연다.
    /// 플러그인 폴더는 Program Files 아래라 저장할 수 없으므로 사본을 연다. 사본이 있으면 그대로 둔다(고친 내용을 지킨다).
    /// </summary>
    internal static class MarkdownSample
    {
        public const string FolderName = "samples";
        public const string ImageName = "markdown-guide.svg";

        public static string FileName(bool english) => english ? "markdown-guide.en.md" : "markdown-guide.ko.md";

        /// <summary>사본을 준비하고 그 경로를 돌려준다. 원본이 없으면 null.</summary>
        public static string Prepare(string pluginDirectory, string configDirectory, bool english)
        {
            string source = Path.Combine(pluginDirectory, "assets", FolderName);
            string target = Path.Combine(configDirectory, FolderName);
            string name = FileName(english);
            if (!File.Exists(Path.Combine(source, name))) return null;

            Directory.CreateDirectory(target);
            foreach (string file in new[] { name, ImageName })
            {
                string from = Path.Combine(source, file);
                string to = Path.Combine(target, file);
                if (File.Exists(from) && !File.Exists(to)) File.Copy(from, to);
            }
            return Path.Combine(target, name);
        }
    }
}
