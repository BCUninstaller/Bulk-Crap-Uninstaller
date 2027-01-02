using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using BulkCrapUninstaller.Avalonia.Core;
using BulkCrapUninstaller.Avalonia.Views.Dialogs;
using BulkCrapUninstaller.Properties;
using Klocman;
using Klocman.Extensions;
using Klocman.Forms.Tools;
using Klocman.Localising;
using Klocman.Tools;
using UninstallTools;
using AvaloniaMsgButton = BulkCrapUninstaller.Avalonia.Views.Dialogs.PressedButton;

namespace BulkCrapUninstaller.Functions
{
    /// <summary>
    ///     Avalonia port of the original MessageBoxes helper. Every prompt, button caption and remembered-choice
    ///     behavior matches the WinForms frontend; only the presentation changed.
    /// </summary>
    internal static class MessageBoxes
    {
        public enum PressedButton
        {
            Cancel,
            Yes,
            No
        }

        public static Window? DefaultOwner
        {
            get => WindowHelper.DefaultOwner;
            set => WindowHelper.DefaultOwner = value;
        }

        private static readonly string ErrorDetails = Localisable.MessageBoxes_Error_details;
        private static readonly string RememberChoice = Localisable.MessageBoxes_RememberChoiceCheckbox;

        // ---------------------------------------------------------------------
        // Helpers
        // ---------------------------------------------------------------------

        private static async Task<bool> AskYesNoAsync(Window? owner, string title, string heading, string details,
            MsgIcon icon, string yesText, string noText, bool detailsBox = true)
        {
            var result = await CustomMessageBox.ShowDialogAsync(owner,
                new MsgBoxSettings(title, heading, details, icon, yesText, noText), null, detailsBox);
            return result == AvaloniaMsgButton.Middle;
        }

        private static async Task InfoAsync(Window? owner, string title, string heading, string details, MsgIcon icon,
            string okText, bool detailsBox = true)
        {
            await CustomMessageBox.ShowDialogAsync(owner,
                new MsgBoxSettings(title, heading, details, icon, okText), null, detailsBox);
        }

        /// <summary>Simple text-only info box (used for short notices).</summary>
        public static Task InfoAsync(string heading, string title, string details, MsgIcon icon = MsgIcon.Info, Window? owner = null)
        {
            return InfoAsync(owner, title, heading, details, icon, Buttons.ButtonOk);
        }

        public static async Task GenericErrorAsync(Window? owner, Exception ex)
        {
            var details = ex.Message + Environment.NewLine + Environment.NewLine + ex.GetType().Name +
                          Environment.NewLine + ex.StackTrace;
            await InfoAsync(owner, "Error - Bulk Crap Uninstaller", "An error has occurred", details, MsgIcon.Error,
                Buttons.ButtonOk);
        }

        public static Task GenericErrorAsync(Exception ex) => GenericErrorAsync(null, ex);

        public static Task GenericErrorAsync(string message)
        {
            return InfoAsync(null, "Error - Bulk Crap Uninstaller", message, string.Empty, MsgIcon.Error, Buttons.ButtonOk, false);
        }

        public static Task GenericErrorAsync(Window? owner, string message)
        {
            return InfoAsync(owner, "Error - Bulk Crap Uninstaller", message, string.Empty, MsgIcon.Error, Buttons.ButtonOk, false);
        }

        // ---------------------------------------------------------------------
        // Rating messages
        // ---------------------------------------------------------------------

        public static Task RatingsDisabledAsync(Window? owner = null)
        {
            return InfoAsync(owner, Localisable.MessageBoxes_RatingErrorTitle,
                Localisable.MessageBoxes_RatingsDisabled_Message, string.Empty, MsgIcon.Warning, Buttons.ButtonOk, false);
        }

        public static Task RatingUnavailableAsync(Window? owner = null)
        {
            return InfoAsync(owner, Localisable.MessageBoxes_RatingErrorTitle,
                Localisable.MessageBoxes_RatingUnavailable_Message, string.Empty, MsgIcon.Warning, Buttons.ButtonOk, false);
        }

        // ---------------------------------------------------------------------
        // Junk / backup questions
        // ---------------------------------------------------------------------

        public static async Task<PressedButton> BackupFailedQuestionAsync(string exMessage, Window? owner = null)
        {
            var result = await CustomMessageBox.ShowDialogAsync(owner,
                new MsgBoxSettings(Localisable.MessageBoxes_Title_Leftover_removal,
                    Localisable.MessageBoxes_BackupFailedQuestion_Message,
                    Localisable.MessageBoxes_BackupFailedQuestion_Details + exMessage,
                    MsgIcon.Warning, Buttons.ButtonContinue, Buttons.ButtonCancel));
            return result == AvaloniaMsgButton.Middle ? PressedButton.Yes : PressedButton.Cancel;
        }

        public static async Task<PressedButton> BackupRegistryQuestionAsync(Window? owner = null)
        {
            var check = new MsgBoxCheckboxSettings(RememberChoice) { DisableRightButton = true };
            var result = await CustomMessageBox.ShowDialogAsync(owner,
                new MsgBoxSettings(Localisable.MessageBoxes_Title_Leftover_removal,
                    Localisable.MessageBoxes_BackupRegistryQuestion_Message,
                    Localisable.MessageBoxes_BackupRegistryQuestion_Details,
                    MsgIcon.Question, Buttons.ButtonCreate, Buttons.ButtonDontCreate, Buttons.ButtonCancel), check, true);
            switch (result)
            {
                case AvaloniaMsgButton.Left:
                    if (check.Result == true) Settings.Default.BackupLeftovers = YesNoAsk.Yes;
                    return PressedButton.Yes;
                case AvaloniaMsgButton.Middle:
                    if (check.Result == true) Settings.Default.BackupLeftovers = YesNoAsk.No;
                    return PressedButton.No;
                default:
                    return PressedButton.Cancel;
            }
        }

        public static Task<bool> ConfirmLowConfidenceQuestionAsync(Window? owner = null)
        {
            return AskYesNoAsync(owner, Localisable.MessageBoxes_Title_Junk_Leftover_removal,
                Localisable.MessageBoxes_ConfirmLowConfidenceQuestion_Message,
                Localisable.MessageBoxes_ConfirmLowConfidenceQuestion_Details,
                MsgIcon.Warning, Buttons.ButtonYes, Buttons.ButtonCancel);
        }

        public static async Task<bool> LookForJunkQuestionAsync(Window? owner = null)
        {
            var current = Settings.Default.MessagesRemoveJunk;
            if (current == YesNoAsk.Yes) return true;
            if (current == YesNoAsk.No) return false;

            var check = new MsgBoxCheckboxSettings(RememberChoice);
            var result = await CustomMessageBox.ShowDialogAsync(owner,
                new MsgBoxSettings(Localisable.MessageBoxes_Title_Junk_Leftover_removal,
                    Localisable.MessageBoxes_LookForJunkQuestion_Message,
                    Localisable.MessageBoxes_LookForJunkQuestion_Details,
                    MsgIcon.Question, Buttons.ButtonYes, Buttons.ButtonNo), check, true);
            var yes = result == AvaloniaMsgButton.Middle;
            if (check.Result == true)
                Settings.Default.MessagesRemoveJunk = yes ? YesNoAsk.Yes : YesNoAsk.No;
            return yes;
        }

        public static async Task NoJunkFoundInfoAsync(Window? owner = null)
        {
            if (Settings.Default.MessagesRemoveJunk == YesNoAsk.Yes)
                return;
            await InfoAsync(owner, Localisable.MessageBoxes_Title_Leftover_removal,
                Localisable.MessageBoxes_NoJunkFoundInfo_Message,
                Localisable.MessageBoxes_NoJunkFoundInfo_Details, MsgIcon.Info, Buttons.ButtonOk);
        }

        // ---------------------------------------------------------------------
        // Selection / generic errors
        // ---------------------------------------------------------------------

        public static Task CanSelectOnlyOneItemInfoAsync(Window? owner = null)
        {
            return InfoAsync(owner, Localisable.MessageBoxes_CanSelectOnlyOneItemInfo_Title,
                Localisable.MessageBoxes_CanSelectOnlyOneItemInfo_Message,
                Localisable.MessageBoxes_CanSelectOnlyOneItemInfo_Details, MsgIcon.Warning, Buttons.ButtonOk);
        }

        public static async Task<bool> DeleteRegKeysConfirmationAsync(string[] affectedKeyNames)
        {
            var result = await CustomMessageBox.ShowDialogAsync(null,
                new MsgBoxSettings(Localisable.MessageBoxes_DeleteRegKeysConfirmation_Title,
                    Localisable.MessageBoxes_DeleteRegKeysConfirmation_Message,
                    string.Format(CultureInfo.InvariantCulture, Localisable.MessageBoxes_DeleteRegKeysConfirmation_Details,
                        string.Join(Environment.NewLine, affectedKeyNames)),
                    MsgIcon.Question, Buttons.ButtonRemove, Buttons.ButtonCancel), null, true);
            return result == AvaloniaMsgButton.Middle;
        }

        public static Task ExportFailedAsync(string exMessage, Window? owner = null)
        {
            return InfoAsync(owner, Localisable.MessageBoxes_ExportFailed_Title,
                Localisable.MessageBoxes_ExportFailed_Message,
                Localisable.MessageBoxes_ExportFailed_Details + ErrorDetails + exMessage,
                MsgIcon.Error, Buttons.ButtonOk);
        }

        public static string GetSystemRestoreDescription(int count)
        {
            return string.Format(CultureInfo.InvariantCulture, Localisable.MessageBoxes_GetSystemRestoreDescription, count);
        }

        public static Task InvalidNewEntryNameAsync(Window? owner = null)
        {
            return InfoAsync(owner, Localisable.MessageBoxes_Title_Rename_uninstaller,
                Localisable.MessageBoxes_InvalidNewEntryName_Message,
                string.Format(CultureInfo.InvariantCulture, Localisable.MessageBoxes_InvalidNewEntryName_Details,
                    string.Join(" ", StringTools.InvalidPathChars.Select(x => x.ToString()).ToArray())),
                MsgIcon.Warning, Buttons.ButtonOk, false);
        }

        public static Task NoNetworkConnectedAsync(Window? owner = null)
        {
            return InfoAsync(owner, Localisable.MessageBoxes_NoNetworkConnected_Open_online_content,
                Localisable.MessageBoxes_NoNetworkConnected_Message,
                Localisable.MessageBoxes_NoNetworkConnected_Details, MsgIcon.Error, Buttons.ButtonOk);
        }

        public static Task NothingToCopyAsync(Window? owner = null)
        {
            return InfoAsync(owner, Localisable.MessageBoxes_Title_Copy_to_clipboard,
                Localisable.MessageBoxes_NothingToCopy_Message, string.Empty, MsgIcon.Warning, Buttons.ButtonOk, false);
        }

        public static Task NoUninstallersSelectedInfoAsync(Window? owner = null)
        {
            return InfoAsync(owner, Localisable.MessageBoxes_NoUninstallersSelectedInfo_Title,
                Localisable.MessageBoxes_NoUninstallersSelectedInfo_Message,
                Localisable.MessageBoxes_NoUninstallersSelectedInfo_Details, MsgIcon.Warning, Buttons.ButtonOk);
        }

        public static async Task<bool> OpenDirectoriesMessageBoxAsync(int sourceDirCount, Window? owner = null)
        {
            if (sourceDirCount <= 0)
            {
                await InfoAsync(owner, Localisable.MessageBoxes_Title_Open_directories,
                    Localisable.MessageBoxes_OpenDirectories_NoDirsToOpen, string.Empty, MsgIcon.Info, Buttons.ButtonOk, false);
                return false;
            }

            if (sourceDirCount == 1) return true;
            return await AskYesNoAsync(owner, Localisable.MessageBoxes_Title_Open_directories,
                string.Format(CultureInfo.CurrentCulture, Localisable.MessageBoxes_OpenDirectoriesMessageBox_OpenMultiple, sourceDirCount),
                string.Empty, MsgIcon.Warning, Buttons.ButtonOk, Buttons.ButtonCancel, false);
        }

        public static Task OpenDirectoryErrorAsync(Exception e, Window? owner = null)
        {
            return InfoAsync(owner, Localisable.MessageBoxes_Title_Open_directories,
                Localisable.MessageBoxes_OpenDirectoryError_Message, ErrorDetails + e.Message, MsgIcon.Error, Buttons.ButtonOk);
        }

        public static Task OpenUninstallListErrorAsync(string exMessage, Window? owner = null)
        {
            return InfoAsync(owner, Localisable.MessageBoxes_Title_Open_Uninstall_List,
                Localisable.MessageBoxes_OpenUninstallListError_Message, exMessage, MsgIcon.Error, Buttons.ButtonClose);
        }

        public static async Task<PressedButton> OpenUninstallListQuestionAsync(Window? owner = null)
        {
            var result = await CustomMessageBox.ShowDialogAsync(owner,
                new MsgBoxSettings(Localisable.MessageBoxes_Title_Open_Uninstall_List,
                    Localisable.MessageBoxes_OpenUninstallListQuestion_Message,
                    Localisable.MessageBoxes_OpenUninstallListQuestion_Details,
                    MsgIcon.Question, Buttons.ButtonKeep, Buttons.ButtonClear, Buttons.ButtonCancel), null, true);
            return result switch
            {
                AvaloniaMsgButton.Left => PressedButton.Yes,
                AvaloniaMsgButton.Middle => PressedButton.No,
                _ => PressedButton.Cancel
            };
        }

        public static Task OpenUrlErrorAsync(Exception e, Window? owner = null)
        {
            return InfoAsync(owner, Localisable.MessageBoxes_Title_Open_urls,
                Localisable.MessageBoxes_OpenUrlError_Message, ErrorDetails + e.Message, MsgIcon.Error, Buttons.ButtonOk);
        }

        public static async Task<bool> OpenUrlsMessageBoxAsync(int sourceDirCount, Window? owner = null)
        {
            if (sourceDirCount <= 0)
            {
                await InfoAsync(owner, Localisable.MessageBoxes_Title_Open_urls,
                    Localisable.MessageBoxes_OpenUrlsMessageBox_No_URLs_to_open_Title, string.Empty, MsgIcon.Info, Buttons.ButtonOk, false);
                return false;
            }

            if (sourceDirCount == 1) return true;
            return await AskYesNoAsync(owner, Localisable.MessageBoxes_Title_Open_urls,
                string.Format(CultureInfo.CurrentCulture, Localisable.MessageBoxes_OpenUrlsMessageBox_OpenMultiple_Message, sourceDirCount),
                string.Empty, MsgIcon.Warning, Buttons.ButtonOk, Buttons.ButtonCancel, false);
        }

        public static Task ProtectedItemErrorAsync(string affectedKeyName, Window? owner = null)
        {
            return InfoAsync(owner, Localisable.MessageBoxes_Title_Modify_protected_items,
                Localisable.MessageBoxes_ProtectedItemError_Message,
                string.Format(CultureInfo.InvariantCulture, Localisable.MessageBoxes_ProtectedItemError_Details, affectedKeyName),
                MsgIcon.Error, Buttons.ButtonOk);
        }

        public static async Task<PressedButton> ProtectedItemsWarningQuestionAsync(string[] affectedKeyNames, Window? owner = null)
        {
            if (affectedKeyNames == null || affectedKeyNames.Length == 0)
                return PressedButton.Yes;
            var result = await CustomMessageBox.ShowDialogAsync(owner,
                new MsgBoxSettings(Localisable.MessageBoxes_Title_Modify_protected_items,
                    Localisable.MessageBoxes_ProtectedItemsWarningQuestion_Message,
                    string.Format(CultureInfo.InvariantCulture, Localisable.MessageBoxes_ProtectedItemsWarningQuestion_Details,
                        string.Join(Environment.NewLine, affectedKeyNames)),
                    MsgIcon.Warning, Buttons.ButtonRemove, Buttons.ButtonCancel), null, true);
            return result == AvaloniaMsgButton.Middle ? PressedButton.Yes : PressedButton.Cancel;
        }

        public static async Task<PressedButton> QuietUninstallersNotAvailableQuestionAsync(string[] nonQuiet, Window? owner = null)
        {
            if (!Settings.Default.MessagesAskRemoveLoudItems)
                return PressedButton.Yes;
            var check = new MsgBoxCheckboxSettings(RememberChoice)
            {
                DisableRightButton = true,
                DisableMiddleButton = true
            };
            var result = await CustomMessageBox.ShowDialogAsync(owner,
                new MsgBoxSettings(Localisable.MessageBoxes_Title_Quiet_uninstall,
                    Localisable.MessageBoxes_QuietUninstallersNotAvailableQuestion_Message,
                    string.Format(CultureInfo.InvariantCulture, Localisable.MessageBoxes_QuietUninstallersNotAvailableQuestion_Details,
                        string.Join(Environment.NewLine, nonQuiet)),
                    MsgIcon.Question, Buttons.ButtonUseLoud, Buttons.ButtonRemove, Buttons.ButtonCancel), check, true);
            switch (result)
            {
                case AvaloniaMsgButton.Left:
                    if (check.Result == true) Settings.Default.MessagesAskRemoveLoudItems = false;
                    return PressedButton.Yes;
                case AvaloniaMsgButton.Middle:
                    return PressedButton.No;
                default:
                    return PressedButton.Cancel;
            }
        }

        public static async Task<PressedButton> ResetSettingsConfirmationAsync(Window? owner = null)
        {
            var result = await CustomMessageBox.ShowDialogAsync(owner,
                new MsgBoxSettings(Localisable.MessageBoxes_Title_Restore_default_settings,
                    Localisable.MessageBoxes_ResetSettingsConfirmation_Message,
                    Localisable.MessageBoxes_ResetSettingsConfirmation_Details,
                    MsgIcon.Warning, Buttons.ButtonReset, Buttons.ButtonCancel), null, true);
            return result == AvaloniaMsgButton.Middle ? PressedButton.Yes : PressedButton.Cancel;
        }

        public static Task<bool> RestartNeededForSettingChangeQuestionAsync(Window? owner = null)
        {
            return AskYesNoAsync(owner, Localisable.MessageBoxes_RestartNeededForSettingChangeQuestion_Title,
                Localisable.MessageBoxes_RestartNeededForSettingChangeQuestion_Message,
                Localisable.MessageBoxes_RestartNeededForSettingChangeQuestion_Details,
                MsgIcon.Question, Buttons.ButtonYes, Buttons.ButtonNo, false);
        }

        public static Task SaveUninstallListErrorAsync(string exMessage, Window? owner = null)
        {
            return InfoAsync(owner, Localisable.MessageBoxes_Title_Save_Uninstall_List,
                Localisable.MessageBoxes_SaveUninstallListError_Message, exMessage, MsgIcon.Error, Buttons.ButtonClose);
        }

        public static Task SearchOnlineErrorAsync(Exception e, Window? owner = null)
        {
            return InfoAsync(owner, Localisable.MessageBoxes_Title_Search_online,
                Localisable.MessageBoxes_SearchOnlineError_Message, ErrorDetails + e.Message, MsgIcon.Error, Buttons.ButtonOk);
        }

        public static async Task<PressedButton> SearchOnlineMessageBoxAsync(int sourceDirCount, Window? owner = null)
        {
            if (sourceDirCount <= 0)
            {
                await InfoAsync(owner, Localisable.MessageBoxes_Title_Search_online,
                    Localisable.MessageBoxes_SearchOnlineMessageBox_NothingToSearchFor_Message, string.Empty, MsgIcon.Info,
                    Buttons.ButtonOk, false);
                return PressedButton.Cancel;
            }

            if (sourceDirCount == 1) return PressedButton.Yes;
            return await AskYesNoAsync(owner, Localisable.MessageBoxes_Title_Search_online,
                string.Format(CultureInfo.CurrentCulture, Localisable.MessageBoxes_OpenDirectoriesMessageBox_OpenMultiple, sourceDirCount),
                string.Empty, MsgIcon.Warning, Buttons.ButtonOk, Buttons.ButtonCancel, false)
                ? PressedButton.Yes
                : PressedButton.Cancel;
        }

        public static Task<bool> SelfUninstallQuestionAsync(Window? owner = null)
        {
            return AskYesNoAsync(owner, Localisable.MessageBoxes_SelfUninstallQuestion_Title,
                Localisable.MessageBoxes_SelfUninstallQuestion_Message,
                Localisable.MessageBoxes_SelfUninstallQuestion_Details,
                MsgIcon.Question, Buttons.ButtonUninstall, Buttons.ButtonCancel, true);
        }

        public static async Task<PressedButton> SysRestoreBeginQuestionAsync(Window? owner = null)
        {
            switch (Settings.Default.MessagesRestorePoints)
            {
                case YesNoAsk.Yes:
                    return PressedButton.Yes;
                case YesNoAsk.No:
                    return PressedButton.No;
            }

            var check = new MsgBoxCheckboxSettings(RememberChoice) { DisableRightButton = true };
            var result = await CustomMessageBox.ShowDialogAsync(owner,
                new MsgBoxSettings(Localisable.MessageBoxes_Title_Create_restore_point,
                    Localisable.MessageBoxes_SysRestoreBeginQuestion_Message,
                    Localisable.MessageBoxes_SysRestoreBeginQuestion_Details,
                    MsgIcon.Question, Buttons.ButtonCreate, Buttons.ButtonDontCreate, Buttons.ButtonCancel), check, true);
            switch (result)
            {
                case AvaloniaMsgButton.Left:
                    if (check.Result == true) Settings.Default.MessagesRestorePoints = YesNoAsk.Yes;
                    return PressedButton.Yes;
                case AvaloniaMsgButton.Middle:
                    if (check.Result == true) Settings.Default.MessagesRestorePoints = YesNoAsk.No;
                    return PressedButton.No;
                default:
                    return PressedButton.Cancel;
            }
        }

        public static async Task<PressedButton> SysRestoreContinueAfterErrorAsync(string exMessage, Window? owner = null)
        {
            var result = await CustomMessageBox.ShowDialogAsync(owner,
                new MsgBoxSettings(Localisable.MessageBoxes_Title_Create_restore_point,
                    Localisable.MessageBoxes_SysRestoreContinueAfterError_Message,
                    Localisable.MessageBoxes_SysRestoreContinueAfterError_Details + ErrorDetails + exMessage,
                    MsgIcon.Warning, Buttons.ButtonContinue, Buttons.ButtonCancel), null, true);
            return result == AvaloniaMsgButton.Middle ? PressedButton.Yes : PressedButton.Cancel;
        }

        public static async Task<PressedButton> TaskStopConfirmationAsync(Window? owner = null)
        {
            var result = await CustomMessageBox.ShowDialogAsync(owner,
                new MsgBoxSettings(Localisable.MessageBoxes_TaskStopConfirmation_Title,
                    Localisable.MessageBoxes_TaskStopConfirmation_Message,
                    Localisable.MessageBoxes_TaskStopConfirmation_Details,
                    MsgIcon.Question, Buttons.ButtonStop, Buttons.ButtonCancel), null, true);
            return result == AvaloniaMsgButton.Middle ? PressedButton.Yes : PressedButton.Cancel;
        }

        public static Task UninstallAlreadyRunningAsync(Window? owner = null)
        {
            return GenericErrorAsync(Localisable.MessageBoxes_UninstallAlreadyRunning_Message);
        }

        public static Task UninstallMsiGuidMissingAsync(Window? owner = null)
        {
            return InfoAsync(owner, Localisable.MessageBoxes_UninstallMsiGuidMissing_Title,
                Localisable.MessageBoxes_UninstallMsiGuidMissing_Message,
                Localisable.MessageBoxes_UninstallMsiGuidMissing_Details, MsgIcon.Warning, Buttons.ButtonOk);
        }

        public static Task ModifyCommandMissingAsync(Window? owner = null)
        {
            return InfoAsync(owner, Localisable.MessageBoxes_ModifyCommandMissing_Title,
                Localisable.MessageBoxes_ModifyCommandMissing_Message,
                Localisable.MessageBoxes_ModifyCommandMissing_Details, MsgIcon.Warning, Buttons.ButtonOk);
        }

        public static Task<bool> UpdateAskToDownloadAsync(Version latestVersion, Window? owner = null)
        {
            if (latestVersion == null) throw new ArgumentNullException(nameof(latestVersion));
            return AskYesNoAsync(owner, Localisable.MessageBoxes_Title_Search_for_updates,
                string.Format(CultureInfo.CurrentCulture, Localisable.MessageBoxes_UpdateAskToDownload_Message, latestVersion),
                "Do you want to open the download page to get the latest version of BCUninstaller?",
                MsgIcon.Info, Buttons.ButtonYes, Buttons.ButtonNo, false);
        }

        public static Task UpdateFailedAsync(string errorMessage, Window? owner = null)
        {
            return InfoAsync(owner, Localisable.MessageBoxes_Title_Search_for_updates,
                Localisable.MessageBoxes_UpdateFailed_Message,
                Localisable.MessageBoxes_UpdateFailed_Details + ErrorDetails + errorMessage,
                MsgIcon.Error, Buttons.ButtonClose);
        }

        public static Task UpdateUptodateAsync(Window? owner = null)
        {
            return InfoAsync(owner, Localisable.MessageBoxes_Title_Search_for_updates,
                Localisable.MessageBoxes_UpdateUptodate_Message,
                Localisable.MessageBoxes_UpdateUptodate_Details, MsgIcon.Info, Buttons.ButtonClose);
        }

        public static Task ForceRunUninstallFailedErrorAsync(Window? owner, IEnumerable<string> failed)
        {
            return InfoAsync(owner, Localisable.MessageBoxes_ForceRunUninstallFailedError_Title,
                Localisable.MessageBoxes_ForceRunUninstallFailedError_Header,
                string.Format(CultureInfo.InvariantCulture, Localisable.MessageBoxes_ForceRunUninstallFailedError_Message,
                    string.Join(Environment.NewLine, failed.ToArray())),
                MsgIcon.Error, Buttons.ButtonClose);
        }

        public static void DisplayHelp()
        {
            var path = GetBundledFilePath(AppInfo.HelpFilename);
            if (path != null) OpenFile(path);
        }

        public static void DisplayLicense()
        {
            var path = GetBundledFilePath(AppInfo.LicenceFilename);
            if (path != null) OpenFile(path);
        }

        public static void DisplayPrivacyPolicy()
        {
            var path = GetBundledFilePath(AppInfo.PrivacyPolicyFilename);
            if (path != null) OpenFile(path);
        }

        private static void OpenFile(string path)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
            }
        }

        public static string? GetBundledFilePath(string filename)
        {
            var path = Path.Combine(Program.AssemblyLocation.FullName, filename);
            if (!File.Exists(path))
            {
                path = Path.Combine(Program.AssemblyLocation.FullName, "..", filename);
                if (!File.Exists(path))
                {
                    _ = GenericErrorAsync("Could not find file " + filename + " in the application folder.");
                    return null;
                }
            }

            return path;
        }

        public static Task<bool> AskToRetryFailedQuietAsLoudAsync(Window? owner, IEnumerable<string> failedNames)
        {
            return AskYesNoAsync(owner, Localisable.MessageBoxes_AskToRetryFailedQuietAsLoud_Title,
                Localisable.MessageBoxes_AskToRetryFailedQuietAsLoud_Header,
                string.Format(CultureInfo.InvariantCulture, "{0}\n\n{1}",
                    Localisable.MessageBoxes_AskToRetryFailedQuietAsLoud_Details,
                    string.Join(Environment.NewLine, failedNames.OrderBy(x => x).ToArray())),
                MsgIcon.Question, Buttons.ButtonYes, Buttons.ButtonNo);
        }

        public static Task UninstallFromDirectoryNothingFoundAsync(Window? owner = null)
        {
            return InfoAsync(owner, Localisable.MessageBoxes_UninstallFromDirectory_Title,
                Localisable.MessageBoxes_UninstallFromDirectoryNothingFound_Message,
                Localisable.MessageBoxes_UninstallFromDirectoryNothingFound_Details,
                MsgIcon.Info, Buttons.ButtonOk);
        }

        public static Task<bool> UninstallFromDirectoryUninstallerFoundAsync(string displayName, string uninstallString, Window? owner = null)
        {
            return AskYesNoAsync(owner, Localisable.MessageBoxes_UninstallFromDirectory_Title,
                string.Format(Localisable.MessageBoxes_UninstallFromDirectoryUninstallerFound_Message, displayName),
                Localisable.MessageBoxes_UninstallFromDirectoryUninstallerFound_Details + "\n\n" + uninstallString,
                MsgIcon.Info, Buttons.ButtonUninstall, Buttons.ButtonSkip);
        }

        public static async Task<PressedButton> AskToSaveUninstallListAsync(Window? owner = null)
        {
            var result = await CustomMessageBox.ShowDialogAsync(owner,
                new MsgBoxSettings(Localisable.MessageBoxes_AskToSaveUninstallList_Title,
                    Localisable.MessageBoxes_AskToSaveUninstallList_Message,
                    Localisable.MessageBoxes_AskToSaveUninstallList_Details,
                    MsgIcon.Question, Buttons.ButtonYes, Buttons.ButtonNo, Buttons.ButtonCancel), null, true);
            return result switch
            {
                AvaloniaMsgButton.Left => PressedButton.Yes,
                AvaloniaMsgButton.Middle => PressedButton.No,
                _ => PressedButton.Cancel
            };
        }

        public static async Task<string?> SelectFolderAsync(string title, Window? owner = null)
        {
            try
            {
                owner ??= WindowHelper.GetActiveWindow();
                if (owner == null) return null;
                var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                {
                    Title = title,
                    AllowMultiple = false
                });
                var folder = folders.FirstOrDefault();
                return folder?.TryGetLocalPath();
            }
            catch (Exception e)
            {
                Console.WriteLine(e);
                return null;
            }
        }

        public static Task CantRenameUninstallerKindAsync(string displayName, UninstallerType uninstallerKind, Window? owner = null)
        {
            return InfoAsync(owner, Localisable.MessageBoxes_Title_Rename_uninstaller,
                string.Format(Localisable.MessageBoxes_CantRenameUninstallerKind_Title, displayName),
                string.Format(Localisable.MessageBoxes_CantRenameUninstallerKind_Details, uninstallerKind.GetLocalisedName()),
                MsgIcon.Error, Buttons.ButtonOk);
        }
    }
}
