using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using KDPVolumeFormatter.Core.Defaults;
using KDPVolumeFormatter.Core.Services;
using KDPVolumeFormatter.Services;
using KDPVolumeFormatter.ViewModels;
using KDPVolumeFormatter.Views;

namespace KDPVolumeFormatter;

public partial class App : Application
{
    public override void Initialize()
    {
        Avalonia.Themes.Fluent.FluentTheme fluent = new();
        Styles.Add(fluent);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();

        var defaults = DefaultsLoader.Load();
        var recentProjects = new RecentProjectsService();
        var jobQueue = new JobQueueService();
        ProjectService? projectService = null;
        MainViewModel? mainVmRef = null;
        projectService = new ProjectService(async (_, ct) =>
        {
            if (projectService?.CurrentFilePath != null)
            {
                mainVmRef?.NotifyAutosaveSaving();
                try
                {
                    await projectService.SaveAsync(null, ct);
                }
                catch (OperationCanceledException) { }
                finally
                {
                    mainVmRef?.NotifyAutosaveCompleted();
                }
            }
        });
        var vm = new MainViewModel(projectService, recentProjects, jobQueue, defaults);
        mainVmRef = vm;
        var window = new MainWindow { DataContext = vm };

        window.Opened += (_, _) =>
        {
            vm.GetStorageProvider = () => window.StorageProvider!;
            vm.OwnerWindow = window;
            vm.ShowMessageAsync = async (title, message) =>
            {
                var dlg = new MessageDialog();
                dlg.SetMessage(title, message);
                await dlg.ShowDialog(window);
                return true;
            };
            vm.ShowRecentProjectsDialogAsync = async () =>
            {
                var dlg = new RecentProjectsDialog();
                dlg.SetPaths(recentProjects.Paths);
                await dlg.ShowDialog(window);
                return dlg.SelectedPath;
            };
            vm.ShowSettingsDialogAsync = async (int? tab) =>
            {
                var dto = AppSettings.LoadFull();
                var dlg = new SettingsDialog();
                dlg.Set(dto);
                dlg.SetInitialTab(tab ?? 0);
                await dlg.ShowDialog(window);
                if (dlg.ResultOk) AppSettings.SaveFull(dlg.GetResult());
            };
            vm.ShowCreateProjectDialogAsync = async () =>
            {
                var dlg = new CreateProjectDialog();
                dlg.Set(vm.Title, vm.Author);
                await dlg.ShowDialog(window);
                if (dlg.ResultOk) return (dlg.BookTitle, dlg.Author);
                return null;
            };
            vm.ShowImportSettingsDialogAsync = async () =>
            {
                var dlg = new ImportSettingsDialog();
                await dlg.ShowDialog(window);
            };
            vm.ShowDetectionRulesDialogAsync = async () =>
            {
                var dlg = new DetectionRulesDialog();
                await dlg.ShowDialog(window);
            };
            vm.ShowTemplatesDialogAsync = async () =>
            {
                var settings = AppSettings.LoadFull();
                var dlg = new TemplatesDialog();
                dlg.SetTemplates(defaults, settings.PromptTemplateOverrides);
                await dlg.ShowDialog(window);
                if (dlg.ResultOk)
                {
                    settings.PromptTemplateOverrides = dlg.GetOverrides();
                    AppSettings.SaveFull(settings);
                }
            };
            vm.ShowAboutDialogAsync = async () =>
            {
                var dlg = new AboutDialog();
                await dlg.ShowDialog(window);
            };
            vm.ShowUserGuideDialogAsync = async () =>
            {
                var dlg = new UserGuideDialog();
                await dlg.ShowDialog(window);
            };
            vm.ShowSupportDialogAsync = async () =>
            {
                var dlg = new SupportDialog();
                await dlg.ShowDialog(window);
            };
        };

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = window;
        }
    }
}
