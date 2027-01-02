using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using BulkCrapUninstaller.Avalonia.Views.Dialogs;
using BulkCrapUninstaller.Functions;
using BulkCrapUninstaller.Properties;
using Klocman.IO;

namespace BulkCrapUninstaller.Avalonia.Core
{
    /// <summary>Avalonia port of Functions.Tools.SystemRestore (same flow, async dialogs).</summary>
    public static class SystemRestoreService
    {
        private static long _currentRestoreId = long.MinValue;

        public static async Task<bool> BeginSysRestoreAsync(int count, bool displayMessage = true, Window? owner = null)
        {
            if (!SysRestore.SysRestoreAvailable()) return false;
            if (_currentRestoreId != long.MinValue) return true;

            switch (displayMessage ? await MessageBoxes.SysRestoreBeginQuestionAsync(owner) : MessageBoxes.PressedButton.Yes)
            {
                case MessageBoxes.PressedButton.Yes:
                    var error = await LoadingDialog.ShowDialogAsync(owner, Localisable.LoadingDialogTitleCreatingRestorePoint, x =>
                    {
                        EndSysRestore();
                        var result = SysRestore.StartRestore(MessageBoxes.GetSystemRestoreDescription(count), out _currentRestoreId, 3);
                        if (result < 0)
                            throw new IOException(Localisable.SysRestoreGenericError);
                    }, false);
                    return error == null ||
                           await MessageBoxes.SysRestoreContinueAfterErrorAsync(error.Message, owner) == MessageBoxes.PressedButton.Yes;
                default:
                    return false;
            }
        }

        public static void CancelSysRestore()
        {
            try
            {
                if (_currentRestoreId != long.MinValue)
                    SysRestore.CancelRestore(_currentRestoreId);
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
            }
            finally
            {
                _currentRestoreId = long.MinValue;
            }
        }

        public static void EndSysRestore()
        {
            try
            {
                if (_currentRestoreId != long.MinValue)
                    SysRestore.EndRestore(_currentRestoreId);
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
            }
            finally
            {
                _currentRestoreId = long.MinValue;
            }
        }
    }
}
