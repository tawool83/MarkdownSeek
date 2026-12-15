using System;
using System.Collections.Generic;
using System.Text;

namespace AIMarkdownPlusPlus.Core.Search
{
    /// <summary>
    /// 검색어 해석. Design Ref: workspace-search §4
    ///
    /// 공백으로 나눈 단어를 모두 포함해야 한다(AND). 큰따옴표로 묶은 것은 붙은 구절 하나다.
    /// 대소문자는 가리지 않는다. 한글은 형태소 분석 없이 부분 문자열로 찾는다("장애"는 "장애가"에도 맞는다).
    /// </summary>
    public sealed class KeywordQuery
    {
        /// <summary>이보다 짧은 검색어(단어 글자 수의 합)는 찾지 않는다.</summary>
        public const int MinLength = 2;

        /// <summary>단어는 이만큼까지만 쓴다. 나머지는 버린다.</summary>
        public const int MaxTerms = 10;

        private KeywordQuery(IReadOnlyList<string> terms)
        {
            Terms = terms;
            int length = 0;
            foreach (string term in terms) length += term.Length;
            IsSearchable = terms.Count > 0 && length >= MinLength;
        }

        /// <summary>찾을 단어와 구절. 겹치는 것은 하나만 남는다.</summary>
        public IReadOnlyList<string> Terms { get; }

        /// <summary>찾을 만한 검색어인가(비어 있거나 너무 짧지 않다).</summary>
        public bool IsSearchable { get; }

        public static KeywordQuery Parse(string text)
        {
            var terms = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            text = text ?? "";

            var current = new StringBuilder();
            bool quoted = false;

            Action flush = () =>
            {
                string term = current.ToString().Trim();
                current.Clear();
                // 구절 안의 여러 공백은 하나로 본다.
                term = CollapseSpaces(term);
                if (term.Length == 0 || terms.Count >= MaxTerms || !seen.Add(term)) return;
                terms.Add(term);
            };

            foreach (char letter in text)
            {
                if (letter == '"')
                {
                    flush();
                    quoted = !quoted;
                    continue;
                }
                if (!quoted && char.IsWhiteSpace(letter))
                {
                    flush();
                    continue;
                }
                current.Append(letter);
            }
            flush();

            return new KeywordQuery(terms);
        }

        private static string CollapseSpaces(string text)
        {
            if (text.IndexOf("  ", StringComparison.Ordinal) < 0 && text.IndexOfAny(new[] { '\t', '\r', '\n' }) < 0) return text;

            var result = new StringBuilder(text.Length);
            bool space = false;
            foreach (char letter in text)
            {
                if (char.IsWhiteSpace(letter))
                {
                    if (!space) result.Append(' ');
                    space = true;
                }
                else
                {
                    result.Append(letter);
                    space = false;
                }
            }
            return result.ToString();
        }
    }
}
