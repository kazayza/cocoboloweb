using MudBlazor;

namespace COCOBOLOERPNEW.Services;

/// <summary>تأكيد موحّد قبل أي إجراء مدمّر في وحدة خامات المصنع.</summary>
public static class MaterialConfirm
{
    public static async Task<bool> AskAsync(IDialogService dialog, string title, string message, string yesText)
    {
        var parameters = new DialogParameters<MudMessageBox>
        {
            { x => x.Title, title },
            { x => x.Message, message },
            { x => x.YesText, yesText },
            { x => x.CancelText, "تراجع" }
        };
        var dlg = await dialog.ShowAsync<MudMessageBox>(title, parameters,
            new DialogOptions { MaxWidth = MaxWidth.ExtraSmall });
        var result = await dlg.Result;
        return result is not null && !result.Canceled;
    }
}
