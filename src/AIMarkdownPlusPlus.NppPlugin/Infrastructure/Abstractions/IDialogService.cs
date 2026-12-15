namespace AIMarkdownPlusPlus.Infrastructure.Abstractions
{
    /// <summary>사용자에게 보이는 대화상자. UI 스레드에서 호출한다.</summary>
    public interface IDialogService
    {
        /// <summary>저장할 파일 경로를 묻는다. 취소하면 null.</summary>
        string ShowSaveFile(string defaultFileName, string initialDirectory, string filter);

        /// <summary>폴더를 고르게 한다. 취소하면 null.</summary>
        string ShowFolderPicker(string description, string initialDirectory);

        /// <summary>예/아니오를 묻는다. 예면 true.</summary>
        bool Confirm(string message);

        /// <summary>
        /// 단추 이름을 정해 묻는다. 누른 단추의 순번, 창을 닫으면 -1. 마지막 단추가 취소(Esc)다.
        /// Design Ref: workspace-search §8.3
        /// </summary>
        int Choose(string message, string[] buttons);

        void ShowInfo(string message);

        void ShowError(string message);
    }
}
