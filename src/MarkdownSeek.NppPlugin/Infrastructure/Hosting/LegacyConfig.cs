using System.IO;

namespace MarkdownSeek.Infrastructure.Hosting
{
    /// <summary>
    /// 이전 이름(AIMarkdownPlusPlus)의 설정 폴더에서 새 폴더로 설정·색인·예시를 옮긴다.
    /// 새 폴더가 아직 없을 때 한 번만 한다. 옛 폴더는 지우지 않는다(대화 기록 chats\, backups\가 남아 있을 수 있다).
    /// WebView2 프로필과 로그는 옮기지 않는다: 새로 만들어도 잃는 것이 없다.
    /// </summary>
    internal static class LegacyConfig
    {
        public const string LegacyName = "AIMarkdownPlusPlus";

        private static readonly string[] Files = { "settings.json" };
        private static readonly string[] Folders = { "index", "samples" };

        /// <summary>옮겼으면 true. pluginsConfigDirectory는 Notepad++의 plugins\config 폴더다.</summary>
        public static bool MigrateIfNeeded(string pluginsConfigDirectory, string newName)
        {
            string from = Path.Combine(pluginsConfigDirectory, LegacyName);
            string to = Path.Combine(pluginsConfigDirectory, newName);
            if (Directory.Exists(to) || !Directory.Exists(from)) return false;

            Directory.CreateDirectory(to);
            foreach (string name in Files)
            {
                string source = Path.Combine(from, name);
                if (File.Exists(source)) File.Copy(source, Path.Combine(to, name));
            }
            foreach (string name in Folders)
            {
                string source = Path.Combine(from, name);
                if (Directory.Exists(source)) CopyFolder(source, Path.Combine(to, name));
            }
            return true;
        }

        private static void CopyFolder(string source, string target)
        {
            Directory.CreateDirectory(target);
            foreach (string file in Directory.GetFiles(source))
            {
                File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
            }
            foreach (string folder in Directory.GetDirectories(source))
            {
                CopyFolder(folder, Path.Combine(target, Path.GetFileName(folder)));
            }
        }
    }
}
