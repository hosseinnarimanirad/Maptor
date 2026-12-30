using System;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
using IRI.Maptor.Presentation.Wpf.Models.Print;
using IRI.Maptor.Presentation.Wpf.ViewModels.Dialogs;
using IRI.Maptor.Core.Common.Exceptions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Presentation.Core.Models.Security;

namespace IRI.Maptor.Presentation.Wpf.Services;

public interface IDialogService
{
    Task<string?> ShowOpenFolderDialogAsync<T>();

    Task<string?> ShowOpenFolderDialogAsync(object? ownerWindow = null);


    // ********************************************************************
    //                          Open File Dialog
    // ********************************************************************
    //string? ShowOpenFileDialog<T>(string filter);
    //string? ShowOpenFileDialog(string filter, object? owner = null);

    Task<string?> ShowOpenFileDialogAsync<T>(string filter);
    Task<string?> ShowOpenFileDialogAsync(string filter, object? ownerWindow = null);
    Task<string?> ShowOpenFileDialogAsync(DataSourceKind kind, object? ownerWindow = null);


    // ********************************************************************
    //                          Open Files Dialog
    // ********************************************************************
    //string[]? ShowOpenFilesDialog<T>(string filter);
    //string[]? ShowOpenFilesDialog(string filter, object? owner = null);

    Task<string[]?> ShowOpenFilesDialogAsync<T>(string filter);
    Task<string[]?> ShowOpenFilesDialogAsync(string filter, object? ownerWindow = null);


    // ********************************************************************
    //                          Save File Dialog
    // ********************************************************************
    //string? ShowSaveFileDialog<T>(string filter, string? fileName = null);
    //string? ShowSaveFileDialog(string filter, object? owner = null, string? fileName = null);

    Task<string?> ShowSaveFileDialogAsync<T>(string filter, string fileName);
    Task<string?> ShowSaveFileDialogAsync(string filter, object? ownerWindow = null, string? fileName = null);
    Task<string?> ShowSaveFileDialogAsync(DataSourceKind kind, object? ownerWindow = null, string? fileName = null);

    // ********************************************************************
    //                          Yes/No Dialog
    // ********************************************************************
    Task<bool?> ShowYesNoDialogAsync<T>(string message);
    Task<bool?> ShowYesNoDialogAsync(string message, object? owner = null);


    // ********************************************************************
    //                          Message Dialog
    // ********************************************************************
    Task ShowMessageAsync<T>(string message, string? title, string? pathMarkup);

    Task ShowLocalizedMessageAsync(string messageKey, string titleKey, object? ownerWindow = null, string? pathMarkup = null);

    Task ShowMessageAsync(string message, string? title, object? ownerWindow = null, string? pathMarkup = null);

    Task ShowErrorMessage(DomainException exception, object? ownerWindow = null);

    Task ShowMessage_DoneSuccessfully(object? ownerWindow = null);

    /// <summary>
    /// Hands the administrator a password the server just generated for <paramref name="userName"/> (password
    /// reset): shown selectable with a Copy button; nothing reaches the clipboard unless that button is pressed.
    /// </summary>
    Task ShowGeneratedPasswordAsync(string userName, string password, object? ownerWindow = null);

    // ********************************************************************
    //                          Notification
    // ********************************************************************

    /// <summary>
    /// Shows a short, non-blocking message at the bottom of the owner window: it takes no focus, closes on click
    /// and, unless <paramref name="closesAutomatically"/> is false, after a few seconds; it replaces a notification
    /// that is still showing. <paramref name="title"/> (optional) is shown above the message. The text is drawn as
    /// given (no digit substitution), so callers localize digits themselves. Returns at once.
    /// </summary>
    void ShowNotification(string message, object? ownerWindow = null, string? title = null, bool closesAutomatically = true);

    // ********************************************************************
    //                          SignUp Dialog
    // ********************************************************************
    //Task<SignUpDialogViewModel?> ShowUserNameSignUpDialogAsync<T>();

    //Task<SignUpDialogViewModel?> ShowUserNameSignUpDialogAsync(object? ownerWindow = null);


    #region Change Password Dialog

    Task<ChangePasswordDialogViewModel?> ShowChangePasswordDialog<T>(Func<IHavePassword, Task<bool>> requestAuthenticateAsync);

    Task<ChangePasswordDialogViewModel?> ShowChangePasswordDialog(object? ownerWindow, Func<IHavePassword, Task<bool>> requestAuthenticateAsync);

    Task<ChangePasswordDialogViewModel?> ShowChangePasswordDialog<T>(Func<IHavePassword, bool> requestAuthenticate);

    Task<ChangePasswordDialogViewModel?> ShowChangePasswordDialog(object? ownerWindow, Func<IHavePassword, bool> requestAuthenticate);

    Task<ChangePasswordDialogViewModel?> ShowChangePasswordDialog(object? ownerWindow, ChangePasswordDialogViewModel viewModel);

    #endregion


    // ********************************************************************
    //                          Show Dialog
    // ********************************************************************
    Task<bool?> ShowDialogAsync<TParent>(Window view, DialogViewModelBase viewModel);

    Task<bool?> ShowDialogAsync(object? ownerWindow, Window view, DialogViewModelBase viewModel);


    // ********************************************************************
    //                          Print To PDF Dialog
    // ********************************************************************
    Task<PrintToPdfDialogOptions?> ShowPrintToPdfDialogAsync(
        object? ownerWindow,
        Func<Task<BitmapSource?>>? mapThumbnailProvider = null,
        PrintToPdfDialogOptions? initialOptions = null);

    // ********************************************************************
    //                          DXF Open Dialog
    // ********************************************************************
    Task<DxfOpenDialogResult?> ShowDxfOpenDialogAsync(object? ownerWindow = null);

    // ********************************************************************
    //                          CSV/TSV Open Dialog
    // ********************************************************************
    Task<CsvTsvOptions?> ShowCsvTsvOpenDialogAsync(object? ownerWindow = null, bool initialIsCsv = true, int? initialSrid = null);

    // ********************************************************************
    //                          GeoJSON/TopoJSON Open Dialog
    // ********************************************************************
    Task<GeoJsonTopoJsonOptions?> ShowGeoJsonTopoJsonOpenDialogAsync(object? ownerWindow = null, bool isGeoJson = true, int? initialSrid = null);

    // ********************************************************************
    //                          Import Options Dialog
    // ********************************************************************

    /// <summary>
    /// The one options dialog for formats that cannot be added from the file alone (CRS and format options,
    /// preview of the first 50 points). Pass the chosen file and its detected kind, or null for both to paste text.
    /// </summary>
    /// <returns>The options, or null when the user cancels.</returns>
    Task<ImportOptionsDialogResult?> ShowImportOptionsDialogAsync(DataSourceKind? kind, string? filePath, object? ownerWindow = null);

    /// <summary>
    /// The file geodatabase picker for <paramref name="viewModel"/>'s datasets.
    /// </summary>
    /// <returns>The ticked datasets and the SRID for those without a coordinate system, or null when the user cancels.</returns>
    Task<(System.Collections.Generic.IReadOnlyList<IRI.Maptor.Core.FileGdb.FileGdbDataset> Datasets, int? FallbackSrid)?> ShowFileGdbDatasetPickerAsync(FileGdbDatasetPickerViewModel viewModel, object? ownerWindow = null);

    /// <summary>
    /// The "export to CAD" window; <paramref name="viewModel"/> holds what the user chose.
    /// </summary>
    /// <returns>True for Export, null when the user cancels.</returns>
    Task<bool?> ShowCadExportDialogAsync(CadExportDialogViewModel viewModel, object? ownerWindow = null);

    /// <summary>
    /// The data catalog: the open data sources of <paramref name="viewModel"/>, to read about and to pick one from.
    /// </summary>
    /// <returns>What the user asked to put on the map, or null when the dialog was only closed.</returns>
    Task<DataCatalogDialogViewModel.DataCatalogDialogResult?> ShowDataCatalogAsync(DataCatalogDialogViewModel viewModel, object? ownerWindow = null);

}