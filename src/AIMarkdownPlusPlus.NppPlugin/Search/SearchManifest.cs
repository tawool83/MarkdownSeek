using AIMarkdownPlusPlus.Infrastructure.Localization;
using AIMarkdownPlusPlus.Infrastructure.Modules;

namespace AIMarkdownPlusPlus.Search
{
    /// <summary>
    /// 검색 모듈의 선언. Design Ref: workspace-search §2, §3
    ///
    /// 검색 패널과 작업 폴더 명령은 늘 있다(단어 검색은 AI 없이 된다).
    /// Toggle의 순번(110)은 이전 "채팅 열기"와 같다. 사용자가 걸어 둔 단축키가 그대로 이어진다.
    /// </summary>
    public static class SearchManifest
    {
        public const string Toggle = "toggle";
        public const string PickWorkspace = "pickWorkspace";
        public const string UseCurrentFolder = "useCurrentFolder";

        public static ModuleManifest Value => new ModuleManifest(
            "search",
            // 미리보기와 같은 쪽에 붙이면 Notepad++가 둘을 탭으로 겹친다. 처음에는 아래에 붙여 둘 다 보이게 한다.
            new PanelSpec(UiText.T("검색", "Search"), "search.html", Toggle, false, PanelSide.Bottom),
            new MenuCommandSpec(Toggle, UiText.T("검색 열기/닫기", "Open/Close Search"), 110, true),
            new MenuCommandSpec(PickWorkspace, UiText.T("작업 폴더 지정...", "Set Work Folder..."), 120),
            new MenuCommandSpec(UseCurrentFolder, UiText.T("현재 문서의 폴더를 작업 폴더로", "Use Current Document\'s Folder as Work Folder"), 130));
    }
}
