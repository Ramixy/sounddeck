using System.Windows;
using SoundDeck.Dialogs;
using SoundDeck.Models;
using Xunit;

namespace SoundDeck.Tests;

public sealed class DialogConstructionTests
{
    [Fact]
    public void Dialogs_CanBeConstructed()
    {
        RunOnSta(() =>
        {
            var dialog = new MicrophoneSetupDialog(
                [new AudioDeviceInfo(string.Empty, "Микрофон по умолчанию")],
                [new AudioDeviceInfo("cable", "CABLE Input")],
                string.Empty,
                    "cable",
                    false,
                    true,
                    1,
                    1.8);

            Assert.Equal("cable", dialog.SelectedVirtualOutput?.Id);
            dialog.Close();

            var addSoundsDialog = new AddSoundsDialog();
            Assert.Empty(addSoundsDialog.SelectedFiles);
            addSoundsDialog.Close();
        });
    }

    private static void RunOnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var app = Application.Current as App ?? new App();
                app.InitializeComponent();
                action();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }
}
