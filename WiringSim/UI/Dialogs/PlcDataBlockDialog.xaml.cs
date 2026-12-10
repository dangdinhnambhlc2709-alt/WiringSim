using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using WiringSim.Models.Plc;
using WiringSim.UI.Services;

namespace WiringSim.UI.Dialogs;

/// <summary>
/// Hộp thoại tạo mới / chỉnh sửa thuộc tính Global Data Block (FEAT-002) trên Windows WPF.
/// Luôn kiểm tra hợp lệ trực tiếp qua <see cref="PlcDataBlockEditorService"/>.
/// </summary>
public partial class PlcDataBlockDialog : Window
{
    private readonly PlcProgramModel _program;
    private readonly PlcDataBlock? _editingDb;

    public int SelectedDbNumber { get; private set; }
    public string SelectedDbName { get; private set; }
    public bool SelectedIsOptimized { get; private set; }

    public PlcDataBlockDialog(PlcProgramModel program, PlcDataBlock? editingDb = null)
    {
        ArgumentNullException.ThrowIfNull(program);
        InitializeComponent();
        SourceInitialized += (_, _) => ThemeManager.ApplyWindowDwmDarkMode(this, ThemeManager.IsEffectiveDark);
        WiringSim.UI.Helpers.WindowChromeHelper.AttachDialogDpiClamp(this);

        _program = program;
        _editingDb = editingDb;

        if (editingDb is not null)
        {
            string editTitle = LocalizationManager.Get("Str.Plc.DbDialogTitleEdit");
            Title = editTitle;
            TxtDialogTitle.Text = editTitle;
            SelectedDbNumber = editingDb.Number;
            SelectedDbName = editingDb.Name;
            SelectedIsOptimized = editingDb.IsOptimized;
        }
        else
        {
            string newTitle = LocalizationManager.Get("Str.Plc.DbDialogTitleNew");
            Title = newTitle;
            TxtDialogTitle.Text = newTitle;

            bool allocated = PlcDataBlockEditorService.TryAllocateNextGlobalDbNumber(program, out int nextNum);
            SelectedDbNumber = allocated ? nextNum : 1;
            SelectedDbName = PlcDataBlockEditorService.SuggestNextGlobalDbName(program, allocated ? nextNum : null);
            SelectedIsOptimized = true;
        }

        TbDbName.Text = SelectedDbName;
        TbDbNumber.Text = SelectedDbNumber.ToString(CultureInfo.InvariantCulture);
        ChkOptimized.IsChecked = SelectedIsOptimized;
        UpdatePreview();
        ValidateInputs(showError: false);
    }

    private void OnDialogLoaded(object sender, RoutedEventArgs e)
    {
        TbDbName.Focus();
        TbDbName.SelectAll();
    }

    private void OnInputTextChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsInitialized) return;
        UpdatePreview();
        ValidateInputs(showError: true);
    }

    private void UpdatePreview()
    {
        if (int.TryParse(TbDbNumber.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int num) && num > 0)
            TxtDbPreview.Text = $"→ %DB{num}";
        else
            TxtDbPreview.Text = "→ %DB?";
    }

    private void OnNumberUpClick(object sender, RoutedEventArgs e)
    {
        int cur = int.TryParse(TbDbNumber.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)
            ? n
            : SelectedDbNumber;
        int next = Math.Clamp(cur + 1, 1, OperandResolver.MaxDbCount);
        TbDbNumber.Text = next.ToString(CultureInfo.InvariantCulture);
    }

    private void OnNumberDownClick(object sender, RoutedEventArgs e)
    {
        int cur = int.TryParse(TbDbNumber.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)
            ? n
            : SelectedDbNumber;
        int prev = Math.Clamp(cur - 1, 1, OperandResolver.MaxDbCount);
        TbDbNumber.Text = prev.ToString(CultureInfo.InvariantCulture);
    }

    private bool ValidateInputs(bool showError)
    {
        string rawName = TbDbName.Text.Trim();
        if (!int.TryParse(TbDbNumber.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int dbNum))
        {
            if (showError)
            {
                TxtValidationError.Text = LocalizationManager.Format("Str.Plc.DbErrNumberRange", 1, OperandResolver.MaxDbCount);
                TxtValidationError.Visibility = Visibility.Visible;
            }
            return false;
        }

        var check = PlcDataBlockEditorService.ValidateDataBlock(_program, dbNum, rawName, _editingDb);
        if (!check.IsValid)
        {
            if (showError)
            {
                TxtValidationError.Text = check.ErrorMessage ?? LocalizationManager.Get(check.ErrorKey ?? "Str.Plc.DbErrInvalidName");
                TxtValidationError.Visibility = Visibility.Visible;
            }
            return false;
        }

        TxtValidationError.Text = string.Empty;
        TxtValidationError.Visibility = Visibility.Collapsed;
        return true;
    }

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        if (!ValidateInputs(showError: true))
            return;

        SelectedDbNumber = int.Parse(TbDbNumber.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture);
        SelectedDbName = PlcAddressHelper.StripQuotes(TbDbName.Text.Trim()).Trim();
        SelectedIsOptimized = ChkOptimized.IsChecked == true;
        DialogResult = true;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }
}
