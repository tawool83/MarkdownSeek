using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using MarkdownSeek.Infrastructure.Hosting;
using Kbg.NppPluginNET.PluginInfrastructure;

namespace MarkdownSeek.Infrastructure.NppAdapters
{
    /// <summary>
    /// Notepad++가 넘겨준 핸들과 등록한 메뉴 명령을 보관한다.
    /// Design Ref: §10.2 — 반입한 연동 템플릿(Infrastructure/Npp)은 고치지 않는다.
    /// 템플릿의 PluginBase는 데모 코드에 묶여 있어 가져오지 않았고, 이 클래스가 그 자리를 대신한다.
    /// </summary>
    internal static class NppSession
    {
        private const int WM_CLOSE = 0x0010;

        public static NppData Data;

        /// <summary>메뉴 명령 목록. Notepad++가 getFuncsArray로 가져간다.</summary>
        public static readonly FuncItems Commands = new FuncItems();

        public static IntPtr Handle => Data._nppHandle;

        /// <summary>메뉴 명령을 등록하고 그 순번을 돌려준다. 이름이 "---"이면 구분선이다.</summary>
        public static int AddCommand(string name, NppFuncItemDelegate handler, bool checkedOnInit = false)
        {
            int index = Commands.Items.Count;
            var item = new FuncItem
            {
                _cmdID = index,
                _itemName = name,
                _pFunc = handler,
                _init2Check = checkedOnInit,
            };
            Commands.Add(item);
            return index;
        }

        public static int AddSeparator() => AddCommand("---", null);

        /// <summary>Notepad++가 실제로 배정한 메뉴 명령 ID. NPPN_TBMODIFICATION 이후에 유효하다.</summary>
        public static int CommandId(int index) => Commands.Items[index]._cmdID;

        public static void SetCommandChecked(int index, bool isChecked)
        {
            Win32.SendMessage(Handle, (uint)NppMsg.NPPM_SETMENUITEMCHECK, CommandId(index), isChecked ? 1 : 0);
        }

        /// <summary>이번 시작에 이전 이름의 설정을 옮겼는지. 로그를 연 뒤에 남긴다.</summary>
        public static bool MigratedFromLegacy { get; private set; }

        public static string MigrationError { get; private set; }

        /// <summary>이 플러그인 전용 설정 폴더. 없으면 만든다.</summary>
        public static string GetPluginConfigDirectory()
        {
            var buffer = new StringBuilder(Win32.MAX_PATH);
            Win32.SendMessage(Handle, (uint)NppMsg.NPPM_GETPLUGINSCONFIGDIR, Win32.MAX_PATH, buffer);
            // 이름을 바꾸기 전(AIMarkdownPlusPlus)의 설정이 있으면 처음 한 번 옮긴다. 실패해도 새로 시작하면 된다.
            try { MigratedFromLegacy = LegacyConfig.MigrateIfNeeded(buffer.ToString(), PluginInfo.Name); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { MigrationError = ex.Message; }

            string directory = Path.Combine(buffer.ToString(), PluginInfo.Name);
            Directory.CreateDirectory(directory);
            return directory;
        }

        public static void RequestClose()
        {
            PostMessage(Handle, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        }

        [DllImport("user32", SetLastError = true)]
        private static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    }
}
