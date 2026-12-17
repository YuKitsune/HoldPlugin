using System;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Fallout.Common;
using Fallout.Common.CI.GitHubActions;
using Fallout.Common.Git;
using Fallout.Common.IO;
using Fallout.Common.Tools.DotNet;
using Fallout.Common.Tools.GitHub;
using Fallout.Common.Tools.GitVersion;
using Fallout.Common.Tools.ILRepack;
using Octokit;
using Serilog;
using VatSysExtensions.Fallout;

[SupportedOSPlatform("Windows")]
[GitHubActions(
    "build",
    GitHubActionsImage.WindowsLatest,
    OnPushBranches = ["main"],
    OnPullRequestBranches = ["main"],
    InvokedTargets = [nameof(Compile)],
    FetchDepth = 0)]
[GitHubActions(
    "release",
    GitHubActionsImage.WindowsLatest,
    OnPushTags = ["v*"],
    InvokedTargets = [nameof(Release)],
    ImportSecrets = [nameof(GitHubToken)],
    EnableGitHubToken = true,
    FetchDepth = 0,
    WritePermissions = [GitHubActionsPermissions.Contents])]
class Build : FalloutBuild
{
    /// Support plugins are available for:
    ///   - JetBrains ReSharper        https://nuke.build/resharper
    ///   - JetBrains Rider            https://nuke.build/rider
    ///   - Microsoft VisualStudio     https://nuke.build/visualstudio
    ///   - Microsoft VSCode           https://nuke.build/vscode

    public static int Main () => Execute<Build>();

    [Parameter("Configuration to build - Default is 'Debug' (local) or 'Release' (server)")]
    readonly Configuration Configuration = IsLocalBuild ? Configuration.Debug : Configuration.Release;

    [Parameter("The name of the vatSys profile to install the extension to. If empty, the extension is installed for all the profiles (usually in Program Files).")]
    readonly string ProfileName;

    [Parameter("Install the plugin build, in place of the extension build")]
    readonly bool InstallAsPlugin;

    [Parameter("Path to vatSys.exe. If empty, the build downloads vatSys.")]
    readonly AbsolutePath VatSysExePath;

    [Parameter("GitHub token for creating releases")]
    [Secret]
    readonly string GitHubToken;

    [GitRepository]
    readonly GitRepository GitRepository;

    [GitVersion]
    readonly GitVersion GitVersion;

    [Parameter("Version to use instead of the GitVersion version (e.g. 1.0.0-rc1)")]
    readonly string ForceVersion;

    const string ReleaseExtensionName = "HoldPlugin";
    const string DebugExtensionName = "HoldPlugin - Debug";
    const string ExtensionAssemblyFileName = "HoldPlugin.dll";

    // Harmony must stay a separate assembly. Do not merge it into the extension assembly.
    const string HarmonyAssemblyFileName = "0Harmony.dll";

    string ExtensionDirectoryName => Configuration == Configuration.Debug ? DebugExtensionName : ReleaseExtensionName;

    AbsolutePath ExtensionProjectPath => RootDirectory / "source" / "HoldPlugin" / "HoldPlugin.csproj";

    // The project builds as a vatSys extension, and as a normal vatSys plugin
    AbsolutePath ExtensionBuildOutputDirectory => TemporaryDirectory / "build" / "extension";
    AbsolutePath PluginBuildOutputDirectory => TemporaryDirectory / "build" / "plugin";

    // The files that the release uploads: the .vsext package of the extension, and the zip file of the plugin
    AbsolutePath PackageOutputDirectory => TemporaryDirectory / "package";
    AbsolutePath PluginPackageDirectory => TemporaryDirectory / "package-plugin";
    AbsolutePath PluginZipPath => PackageOutputDirectory / $"HoldPlugin.{GetSemanticVersion()}.zip";

    Target Compile => _ => _
        .Executes(async () =>
        {
            var version = GetSemanticVersion();
            var vatSysExePath = await GetVatSysExePath();
            Log.Information(
                "Building version {Version} with configuration {Configuration}",
                version,
                Configuration);

            CompileExtensionBuild(vatSysExePath, version);
            CompilePluginBuild(vatSysExePath, version);
        });

    Target Repack => _ => _
        .DependsOn(Compile)
        .Executes(() =>
        {
            RepackAssembly(ExtensionBuildOutputDirectory);
            RepackAssembly(PluginBuildOutputDirectory);
        });

    Target Uninstall => _ => _
        .Executes(() =>
        {
            ExtensionBuildTasks.Uninstall(DebugExtensionName, ProfileName);
            ExtensionBuildTasks.Uninstall(ReleaseExtensionName, ProfileName);
        });

    // Installs the extension, or the plugin. Do not install both, because vatSys would run the extension two times.
    Target Install => _ => _
        .DependsOn(Repack)
        .DependsOn(Uninstall)
        .Executes(() =>
        {
            if (!InstallAsPlugin)
            {
                ExtensionBuildTasks.Install(ExtensionBuildOutputDirectory, ExtensionDirectoryName, ProfileName);
                return;
            }

            var pluginDirectory = ExtensionBuildTasks.GetPluginsDirectory(ProfileName) / ExtensionDirectoryName;
            try
            {
                pluginDirectory.CreateOrCleanDirectory();
                foreach (var file in PluginBuildOutputDirectory.GetFiles())
                    file.CopyToDirectory(pluginDirectory, ExistsPolicy.MergeAndOverwrite);
            }
            catch (UnauthorizedAccessException ex)
            {
                // Usually, the plugins directory for all the profiles is in Program Files
                throw new UnauthorizedAccessException(
                    $"Cannot change {pluginDirectory}: {ex.Message} Run the build again as an administrator, or set " +
                    "--profile-name to install the plugin to a profile.",
                    ex);
            }

            Log.Information("Plugin installed to {PluginDirectory}", pluginDirectory);
        });

    Target Package => _ => _
        .DependsOn(Repack)
        .Requires(() => Configuration == Configuration.Release)
        .Executes(() =>
        {
            PackageOutputDirectory.CreateOrCleanDirectory();

            // The extension
            ExtensionBuildTasks.Pack(ExtensionBuildOutputDirectory, PackageOutputDirectory, "HoldExtension", GetSemanticVersion());

            // The plugin
            var unblockDllsScript = RootDirectory / "unblock-dlls.bat";

            PluginPackageDirectory.CreateOrCleanDirectory();
            foreach (var absolutePath in PluginBuildOutputDirectory.GetFiles().Where(f => f.Extension != ".pdb"))
                absolutePath.CopyToDirectory(PluginPackageDirectory, ExistsPolicy.MergeAndOverwrite);

            unblockDllsScript.CopyToDirectory(PluginPackageDirectory, ExistsPolicy.FileOverwrite);

            Log.Information("Packaging {OutputDirectory} to {ZipPath}", PluginPackageDirectory, PluginZipPath);
            PluginPackageDirectory.ZipTo(PluginZipPath);
        });

    Target Release => _ => _
        .DependsOn(Package)
        .Requires(() => GitHubToken)
        .Requires(() => GitRepository)
        .Requires(() => Configuration == Configuration.Release)
        .Executes(async () =>
        {
            var version = GetSemanticVersion();
            var tagName = $"v{version}";

            Log.Information("Creating GitHub release {TagName}", tagName);

            var credentials = new Credentials(GitHubToken);
            var githubClient = new GitHubClient(new ProductHeaderValue("nuke-build"))
            {
                Credentials = credentials
            };

            var repositoryOwner = GitRepository.GetGitHubOwner();
            var repositoryName = GitRepository.GetGitHubName();

            var newRelease = new NewRelease(tagName)
            {
                Name = version,
                Draft = false,
                Prerelease = false,
                GenerateReleaseNotes = true
            };

            var release = await githubClient.Repository.Release.Create(repositoryOwner, repositoryName, newRelease);
            Log.Information("Release created: {ReleaseUrl}", release.HtmlUrl);

            // The .vsext package is a zip file too
            foreach (var packagePath in PackageOutputDirectory.GetFiles())
            {
                using var packageStream = File.OpenRead(packagePath);
                var assetUpload = new ReleaseAssetUpload
                {
                    FileName = packagePath.Name,
                    ContentType = "application/zip",
                    RawData = packageStream
                };

                var asset = await githubClient.Repository.Release.UploadAsset(release, assetUpload);
                Log.Information("Asset uploaded: {AssetUrl}", asset.BrowserDownloadUrl);
            }
        });

    // Do not set the assembly version in these builds. The SDK makes it from the version. If the build or the project
    // sets it, the XAML compiler adds it to the pack URIs of the views, and WPF can read the XAML of another build that
    // has the same assembly version (for example, two debug builds).

    // Builds the vatSys extension
    void CompileExtensionBuild(AbsolutePath vatSysExePath, string version)
    {
        DotNetTasks.DotNetBuild(s => s
            .SetProjectFile(ExtensionProjectPath)
            .SetConfiguration(Configuration)
            .SetOutputDirectory(ExtensionBuildOutputDirectory)
            .SetVersion(version)
            .SetFileVersion(GetMajorMinorPatch())
            .SetInformationalVersion(version)
            .SetProperty("VatSysExePath", vatSysExePath));
    }

    // Builds the normal vatSys plugin. The PLUGIN symbol adds the Plugin class.
    void CompilePluginBuild(AbsolutePath vatSysExePath, string version)
    {
        DotNetTasks.DotNetBuild(s => s
            .SetProjectFile(ExtensionProjectPath)
            .SetConfiguration(Configuration)
            .SetOutputDirectory(PluginBuildOutputDirectory)
            .SetVersion(version)
            .SetFileVersion(GetMajorMinorPatch())
            .SetInformationalVersion(version)
            .SetProperty("VatSysExePath", vatSysExePath)
            .SetProperty("BuildAsPlugin", true)
            // The plugin build has its own obj directory, so that the two builds do not use the files of each other
            .SetProperty("IntermediateOutputPath", @"obj\Plugin\"));

        // The VatSysExtensions.Hosting package copies extension.json to the output directory. The plugin build must not
        // contain it: in a vatSys plugins directory, the extension host would also load the plugin as an extension.
        (PluginBuildOutputDirectory / ExtensionBuildTasks.ManifestFileName).DeleteFile();
    }

    // Merges all the dependencies, except Harmony, into the extension assembly, and deletes the merged files
    void RepackAssembly(AbsolutePath outputDirectory)
    {
        var mainAssembly = outputDirectory / ExtensionAssemblyFileName;
        var assembliesToMerge = outputDirectory
            .GlobFiles("*.dll")
            .Except([mainAssembly, outputDirectory / HarmonyAssemblyFileName])
            .ToArray();

        if (!mainAssembly.FileExists())
            throw new Exception($"Main assembly not found: {mainAssembly}");

        if (assembliesToMerge.Length == 0)
        {
            Log.Information("No assemblies found to repack, skipping");
            return;
        }

        // Do not internalize: the extension host finds the VatSysExtensions.Hosting types by their public full names
        var settings = new ILRepackSettings()
            .SetAssemblies([mainAssembly.ToString(), ..assembliesToMerge.Select(a => a.ToString())])
            .SetInternalize(false)
            .SetParallel(true)
            .SetOutput(mainAssembly.ToString())
            .SetLib(outputDirectory.ToString());  // Tell ILRepack where to find referenced assemblies

        Log.Information("Repacking {Count} assemblies into {MainAssembly}", assembliesToMerge.Length, mainAssembly);
        foreach (var assembly in assembliesToMerge)
            Log.Information("  - {Assembly}", assembly.Name);

        ILRepackTasks.ILRepack(settings);

        foreach (var assembly in assembliesToMerge)
            assembly.DeleteFile();
    }

    // The parameter, or the vatSys that is installed, or a vatSys that the build downloaded before or downloads now. So
    // you do not need vatSys to build the extension (for example, in GitHub Actions).
    async Task<AbsolutePath> GetVatSysExePath() =>
        VatSysExePath ?? await VatSysBuildTasks.FindOrDownloadVatSys();

    // The file version cannot have a pre-release label or build metadata.
    string GetMajorMinorPatch()
    {
        if (!string.IsNullOrEmpty(ForceVersion))
        {
            return ForceVersion.Split('-', '+')[0];
        }

        return GitVersion?.MajorMinorPatch ?? "0.0.0";
    }

    private string GetSemanticVersion()
    {
        if (!string.IsNullOrEmpty(ForceVersion))
        {
            return ForceVersion;
        }

        if (GitVersion is null)
        {
            return "0.0.0";
        }

        // For main/master branch: use major.minor.patch (e.g., "1.2.3")
        if (GitVersion.BranchName is "main" or "master")
        {
            return GitVersion.MajorMinorPatch;
        }

        // For feature branches: use major.minor.patch-feature-name (e.g., "1.2.3-feature-name")
        if (GitVersion.BranchName.StartsWith("feature/") || GitVersion.BranchName.StartsWith("features/"))
        {
            var featureName = GitVersion.BranchName
                .Replace("feature/", "")
                .Replace("features/", "")
                .Replace("/", "-")
                .Replace("_", "-");
            return $"{GitVersion.MajorMinorPatch}-{featureName}";
        }

        // For other branches (develop, hotfix, etc.): use SemVer format
        return GitVersion.SemVer;
    }
}
