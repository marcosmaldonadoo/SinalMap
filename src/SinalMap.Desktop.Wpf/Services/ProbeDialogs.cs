using System.IO;
using System.Windows;
using Microsoft.Win32;
using SinalMap.Presentation;

namespace SinalMap.Desktop.Wpf.Services;

internal sealed class ProbeDialogs(Window owner) : IProbeDialogs
{
    private Window ActiveOwner => owner is MainWindow { ActiveFloorPlanWindow: { } plan } ? plan : owner;

    public string? ChooseOutputFolder(string currentFolder)
    {
        var dialog = new OpenFolderDialog { Title = "Salvar resultado da coleta — escolha uma pasta", Multiselect = false, AddToRecent = false };
        if (Directory.Exists(currentFolder)) dialog.InitialDirectory = currentFolder;
        return dialog.ShowDialog(ActiveOwner) == true ? dialog.FolderName : null;
    }

    public string? ChooseSessionFile()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Abrir coleta salva", Filter = "Coleta JSON (*.json)|*.json", Multiselect = false,
            CheckFileExists = true, AddToRecent = false
        };
        return dialog.ShowDialog(ActiveOwner) == true ? dialog.FileName : null;
    }

    public bool ConfirmDiscard()
    {
        var dialog = new ConfirmationWindow("Descartar sessão não salva",
            "A sessão ainda não foi salva. Descartar os dados em memória? Essa ação não apaga arquivos já salvos.", "Descartar sessão") { Owner = ActiveOwner };
        return dialog.ShowDialog() == true && dialog.Choice == ConfirmationChoice.Confirm;
    }
}
