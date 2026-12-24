// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.Remastered.API.Model;
using Snap.Hutao.Remastered.Core;
using Snap.Hutao.Remastered.Core.Diagnostics;
using Snap.Hutao.Remastered.Core.ExceptionService;
using Snap.Hutao.Remastered.Core.LifeCycle.InterProcess.FullTrust;
using Snap.Hutao.Remastered.Core.Setting;
using Snap.Hutao.Remastered.Factory.Process;
using Snap.Hutao.Remastered.Service.Game.FileSystem;
using Snap.Hutao.Remastered.Service.Game.Configuration;
using Snap.Hutao.Remastered.Service.Game.Launching.Context;
using Snap.Hutao.Remastered.Service.Plugin;
using Snap.Hutao.Remastered.Service.Notification;
using System.Net.Http;
using Snap.Hutao.Remastered.Web.Hutao;
using Snap.Hutao.Remastered.Web.Hutao.Response;
using Snap.Hutao.Remastered.Web.Response;
using System.IO;
using System.IO.MemoryMappedFiles;
using Windows.Devices.Input;

namespace Snap.Hutao.Remastered.Service.Game.Island;

public sealed class GameIslandInterop : IGameIslandInterop
{
    private const string IslandEnvironmentName = "4F3E8543-40F7-4808-82DC-21E48A6037A7";

    private readonly bool resume;

    private string? islandPath;
    private int accumulatedBadStateCount;
    private uint previousUid;

    public GameIslandInterop(bool resume)
    {
        this.resume = resume;
    }

    public ValueTask BeforeAsync(BeforeLaunchExecutionContext context)
    {
        if (resume)
        {
            return ValueTask.CompletedTask;
        }

        GameInstallationInfo installation = GameInstallationReader.Read(context.FileSystem.GameFilePath, context.FileSystem.GameConfigurationFilePath, context.FileSystem.ScriptVersionFilePath, context.FileSystem.IsExecutableOversea);
        if (installation.HasVersionConflict)
        {
            throw HutaoException.NotSupported(SH.ServiceGameIslandVersionConflict);
        }
        Version? configVersion = installation.ConfigVersion;
        // Prefer the raw three-part version from config.ini (e.g. "7.3.0");
        // the Island module is named with that exact form.
        string gameVersion = configVersion?.ToString(3) ?? installation.InstalledVersion?.ToString(3) ?? string.Empty;
        if (string.IsNullOrEmpty(gameVersion))
        {
            throw HutaoException.NotSupported(SH.ServiceGameIslandFileSystemGetGameVersionFailed);
        }
        // The injection DLL is shipped locally next to the executable so the
        // standalone build does not depend on the (now-defunct) remote
        // Snap.ContentDelivery catalogue. Fall back to the data repository only
        // if a copy was previously synced there.
        string localContentDeliveryDirectory = Path.Combine(
            AppContext.BaseDirectory,
            "Snap.Hutao.Remastered.ContentDelivery");
        string repoPath = Directory.Exists(localContentDeliveryDirectory)
            ? localContentDeliveryDirectory
            : Path.Combine(HutaoRuntime.GetDataRepositoryDirectory(), "Snap.ContentDelivery");
        islandPath = Path.Combine(repoPath, $"Snap.Hutao.Remastered.UnlockerIsland_{gameVersion}.dll");
        // All BeforeAsync handlers run before CreateProcess. If a matching
        // Island module for this game version is not present, the standalone
        // build degrades to launching the game without island injection rather
        // than aborting the whole launch.
        if (!File.Exists(islandPath))
        {
            islandPath = null;
        }
        return ValueTask.CompletedTask;
    }

    public async ValueTask WaitForExitAsync(LaunchExecutionContext context, CancellationToken token = default)
    {
        MemoryMappedFile file;
        if (resume)
        {
            try
            {
                file = MemoryMappedFile.OpenExisting(IslandEnvironmentName);
            }
            catch (FileNotFoundException)
            {
                // https://github.com/DGP-Studio/Snap.Hutao.Remastered/issues/2540
                // Simply return if the game is running without island injected previously
                return;
            }
        }
        else
        {
            file = MemoryMappedFile.CreateOrOpen(IslandEnvironmentName, 1024);
        }

        using (file)
        {
            using (MemoryMappedViewAccessor accessor = file.CreateViewAccessor())
            {
                nint handle = accessor.SafeMemoryMappedViewHandle.DangerousGetHandle();
                InitializeIslandEnvironment(handle, context.LaunchOptions, context.IsOversea);
                if (!resume)
                {
                    if (context.Process is not FullTrustProcess fullTrustProcess)
                    {
                        throw HutaoException.InvalidOperation("Process is not full trust");
                    }

                    // A null islandPath means no matching Island module was found
                    // for this game version; the launch proceeds without island.
                    if (!string.IsNullOrEmpty(islandPath) && File.Exists(islandPath))
                    {
                        fullTrustProcess.LoadLibrary(FullTrustLoadLibraryRequest.Create("Island", islandPath));
                    }

                    IPluginService pluginService = context.PluginService;

                    // Load dll in inject of plugins
                    foreach (PluginInfo plugin in pluginService.GetAllPluginInfos())
                    {
                        if (!plugin.IsEnabled) continue;

                        string? pluginDirectory = pluginService.GetPluginPath(plugin.Id);
                        if (pluginDirectory is null) continue;
                        if (!Directory.Exists(Path.Combine(pluginDirectory, "inject"))) continue;

                        string injectPath = Path.Combine(pluginDirectory, "inject");

                        foreach (FileInfo inject in new DirectoryInfo(injectPath).GetFiles("*.dll", SearchOption.TopDirectoryOnly))
                        {
                            fullTrustProcess.LoadLibrary(FullTrustLoadLibraryRequest.Create($"{plugin.Manifest.Name}::{inject.Name}", inject.FullName));
                        }
                    }

                    fullTrustProcess.ResumeMainThread();
                }

                await PeriodicUpdateIslandEnvironmentAsync(context, handle, token).ConfigureAwait(false);
            }
        }
    }

    private static unsafe void InitializeIslandEnvironment(nint handle, LaunchOptions options, bool isOversea)
    {
        IslandEnvironment* pIslandEnvironment = (IslandEnvironment*)handle;

        pIslandEnvironment->IsOversea = isOversea;
        pIslandEnvironment->ProvideOffsets = Win32.Foundation.BOOL.FALSE;

        if (LocalSetting.Get(SettingKeys.LaunchForceUsingTouchScreen, false))
        {
            pIslandEnvironment->UsingTouchScreen = IsIntegratedTouchPresent();
        }
        else
        {
            pIslandEnvironment->UsingTouchScreen = options.UsingTouchScreen.Value;
        }

        UpdateIslandEnvironment(handle, options);
    }

    private static unsafe IslandEnvironmentView UpdateIslandEnvironment(nint handle, LaunchOptions options)
    {
        IslandEnvironment* pIslandEnvironment = (IslandEnvironment*)handle;
        pIslandEnvironment->ProvideOffsets = Win32.Foundation.BOOL.FALSE;

        pIslandEnvironment->EnableSetFieldOfView = options.IsSetFieldOfViewEnabled.Value;
        pIslandEnvironment->FieldOfView = options.TargetFov.Value;
        pIslandEnvironment->DisablePlayerPerspective = options.DisablePlayerPerspective.Value;
        pIslandEnvironment->DisablePlayerDiveMosaic = options.DisablePlayerDiveMosaic.Value;
        pIslandEnvironment->DisableFog = options.DisableFog.Value;
        pIslandEnvironment->EnableSetTargetFrameRate = options.IsSetTargetFrameRateEnabled.Value;
        pIslandEnvironment->TargetFrameRate = options.TargetFps.Value;
        pIslandEnvironment->RemoveOpenTeamProgress = options.RemoveOpenTeamProgress.Value;
        pIslandEnvironment->HideQuestBanner = options.HideQuestBanner.Value;
        pIslandEnvironment->DisableEventCameraMove = options.DisableEventCameraMove.Value;
        pIslandEnvironment->DisableShowDamageText = options.DisableShowDamageText.Value;
        pIslandEnvironment->RedirectCombineEntry = options.RedirectCombineEntry.Value;
        pIslandEnvironment->ResinListItemId000106Allowed = options.ResinListItemId000106Allowed.Value;
        pIslandEnvironment->ResinListItemId000201Allowed = options.ResinListItemId000201Allowed.Value;
        pIslandEnvironment->ResinListItemId107009Allowed = options.ResinListItemId107009Allowed.Value;
        pIslandEnvironment->ResinListItemId107012Allowed = options.ResinListItemId107012Allowed.Value;
        pIslandEnvironment->ResinListItemId220007Allowed = options.ResinListItemId220007Allowed.Value;
        pIslandEnvironment->DisplayPaimon = options.DisplayPaimon.Value;
        pIslandEnvironment->HideGrass = options.HideGrass.Value;
        pIslandEnvironment->DebugMode = options.DebugMode.Value;
        pIslandEnvironment->HidePlayerInfo = options.HidePlayerInfo.Value;
        pIslandEnvironment->GamepadHotSwitchEnabled = options.GamepadHotSwitchEnabled.Value;
        pIslandEnvironment->EnableInLevelClockPageSpeedUp = options.EnableInLevelClockPageSpeedUp.Value;
        pIslandEnvironment->CombineHotkey = options.CombineMenuHotkey.Value;
        pIslandEnvironment->WeakMapCheck = options.WeakMapCheck.Value;
        pIslandEnvironment->FastSkipTalk = options.FastSkipTalk.Value;
        pIslandEnvironment->RedirectCatherine = options.RedirectCatherine.Value;

        return pIslandEnvironment->View;
    }

    private static bool IsIntegratedTouchPresent()
    {
        IReadOnlyList<PointerDevice> devices = PointerDevice.GetPointerDevices();

        // ReSharper disable once ForCanBeConvertedToForeach
        // https://github.com/microsoft/CsWinRT/issues/747
        for (int i = 0; i < devices.Count; i++)
        {
            PointerDevice device = devices[i];
            if (device is { PointerDeviceType: PointerDeviceType.Touch, IsIntegrated: true })
            {
                return true;
            }
        }

        return false;
    }

    private static ValueTask HandleUidChangedAsync(LaunchExecutionContext context, uint uid, CancellationToken token)
    {
        // Offline/local mode: skip remote account ban verification (server discontinued).
        _ = context;
        _ = uid;
        _ = token;
        return ValueTask.CompletedTask;
    }

    private async ValueTask PeriodicUpdateIslandEnvironmentAsync(LaunchExecutionContext context, nint handle, CancellationToken token)
    {
        using (PeriodicTimer timer = new(TimeSpan.FromMilliseconds(500)))
        {
            while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
            {
                if (!context.Process.IsRunning)
                {
                    break;
                }

                IslandEnvironmentView view = UpdateIslandEnvironment(handle, context.LaunchOptions);
                if (Interlocked.Exchange(ref previousUid, view.Uid) != view.Uid)
                {
                    await HandleUidChangedAsync(context, view.Uid, token).ConfigureAwait(false);
                }

                if (view.State is IslandState.None or IslandState.Stopped)
                {
                    if (Interlocked.Increment(ref accumulatedBadStateCount) >= 10)
                    {
                        HutaoException.Throw($"UnlockerIsland in bad state for too long, last state: {view.State}");
                    }
                }
                else
                {
                    unsafe
                    {
                        // Size 由 DLL 写入（DLL 侧不再校验 Provider 的大小），这里只由 UI 判断版本是否匹配
                        if (view.State is IslandState.Started && view.Size < sizeof(IslandEnvironment))
                        {
                            HutaoException.Throw("IslandEnvironment size mismatch");
                        }
                    }

                    Interlocked.Exchange(ref accumulatedBadStateCount, 0);
                }
            }
        }
    }
}
