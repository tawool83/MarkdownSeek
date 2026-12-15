using System;
using System.Security.Cryptography;
using System.Text;

namespace AIMarkdownPlusPlus.Core.Indexing
{
    /// <summary>
    /// 조각 열쇠 = 임베딩에 보내는 글(UTF-8)의 SHA-256 앞 16바이트, 16진수 32자. Design Ref: workspace-search §5.1
    ///
    /// 파일 경로와 이름은 글에 들어가지 않는다. 그래서 이름을 바꾸거나 옮기거나 복사해도 열쇠가 그대로이고 다시 임베딩하지 않는다.
    /// </summary>
    public static class ChunkKey
    {
        public const int ByteLength = 16;

        public static string Of(string embedText)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] digest = sha.ComputeHash(Encoding.UTF8.GetBytes(embedText ?? ""));
                return ToHex(digest, ByteLength);
            }
        }

        /// <summary>파일 내용(바이트)의 SHA-256 전체, 16진수. 이름 변경을 짝지을 때 쓴다.</summary>
        public static string HashBytes(byte[] bytes)
        {
            using (SHA256 sha = SHA256.Create())
            {
                return ToHex(sha.ComputeHash(bytes ?? new byte[0]), 32);
            }
        }

        /// <summary>작업 폴더마다 색인을 따로 두는 폴더 이름. 루트(소문자)의 SHA-256 앞 16자.</summary>
        public static string FolderName(string root)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] digest = sha.ComputeHash(Encoding.UTF8.GetBytes((root ?? "").TrimEnd('\\', '/').ToLowerInvariant()));
                return ToHex(digest, 8);
            }
        }

        internal static string ToHex(byte[] bytes, int count)
        {
            var text = new StringBuilder(count * 2);
            for (int i = 0; i < count; i++) text.Append(bytes[i].ToString("x2"));
            return text.ToString();
        }

        internal static byte[] FromHex(string key)
        {
            if (key == null || key.Length != ByteLength * 2) throw new ArgumentException("A chunk key has 32 hex digits.", nameof(key));
            var bytes = new byte[ByteLength];
            for (int i = 0; i < ByteLength; i++) bytes[i] = Convert.ToByte(key.Substring(i * 2, 2), 16);
            return bytes;
        }
    }
}
