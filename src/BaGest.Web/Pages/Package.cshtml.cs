using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using BaGest.Core;
using Markdig;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NuGet.Frameworks;
using NuGet.Versioning;

namespace BaGest.Web;

public class PackageModel : PageModel
{
    private static readonly MarkdownPipeline MarkdownPipeline;

    // Release notes are often plain text, where each line break is meant to show.
    private static readonly MarkdownPipeline ReleaseNotesPipeline;

    private readonly IPackageService _packages;
    private readonly IPackageContentService _content;
    private readonly ISearchService _search;
    private readonly IUrlGenerator _url;

    static PackageModel()
    {
        MarkdownPipeline = new MarkdownPipelineBuilder()
            .UseAdvancedExtensions()
            .Build();

        ReleaseNotesPipeline = new MarkdownPipelineBuilder()
            .UseAdvancedExtensions()
            .UseSoftlineBreakAsHardlineBreak()
            .Build();
    }

    public PackageModel(
        IPackageService packages,
        IPackageContentService content,
        ISearchService search,
        IUrlGenerator url)
    {
        _packages = packages ?? throw new ArgumentNullException(nameof(packages));
        _content = content ?? throw new ArgumentNullException(nameof(content));
        _search = search ?? throw new ArgumentNullException(nameof(search));
        _url = url ?? throw new ArgumentNullException(nameof(url));
    }

    public bool Found { get; private set; }

    public Package Package { get; private set; }

    public bool IsDotnetTemplate { get; private set; }
    public bool IsDotnetTool { get; private set; }
    public DateTime LastUpdated { get; private set; }
    public long TotalDownloads { get; private set; }

    public IReadOnlyList<PackageDependent> UsedBy { get; set; }
    public IReadOnlyList<DependencyGroupModel> DependencyGroups { get; private set; }
    public IReadOnlyList<VersionModel> Versions { get; private set; }

    public DeprecationModel Deprecation { get; private set; }

    public HtmlString Readme { get; private set; }

    public HtmlString ParsedReleaseNotes { get; private set; }

    public HtmlString ParsedLicenseFile { get; private set; }

<<<<<<< HEAD
    public string IconUrl { get; private set; } = null;
=======
    public string IconUrl { get; private set; }
>>>>>>> e9eae12 (Add license handling to package content and routes)
    public string LicenseExpressionUrl { get; private set; }
    public string LicenseFileUrl { get; private set; }
    public string LicenseUrl { get; private set; }
    
    public string PackageDownloadUrl { get; private set; }

    public async Task OnGetAsync(string id, string version, CancellationToken cancellationToken)
    {
        var packages = await _packages.FindPackagesAsync(id, cancellationToken);
        var listedPackages = packages.Where(p => p.Listed).ToList();

        // Try to find the requested version.
        if (NuGetVersion.TryParse(version, out var requestedVersion))
        {
            Package = packages.SingleOrDefault(p => p.Version == requestedVersion);
        }

        // Otherwise try to display the latest version.
        if (Package == null)
        {
            Package = listedPackages.OrderByDescending(p => p.Version).FirstOrDefault();
        }

        if (Package == null)
        {
            Package = new Package { Id = id };
            Found = false;
            return;
        }

        var packageVersion = Package.Version;

        Found = true;
        IsDotnetTemplate = Package.PackageTypes.Any(t => t.Name.Equals("Template", StringComparison.OrdinalIgnoreCase));
        IsDotnetTool = Package.PackageTypes.Any(t => t.Name.Equals("DotnetTool", StringComparison.OrdinalIgnoreCase));
        LastUpdated = packages.Max(p => p.Published);
        TotalDownloads = packages.Sum(p => p.Downloads);

        var dependents = await _search.FindDependentsAsync(Package.Id, cancellationToken);

        UsedBy = dependents.Data;
        Deprecation = ToDeprecationOrNull(Package);
        DependencyGroups = ToDependencyGroups(Package);
        Versions = ToVersions(listedPackages, packageVersion);

        if (Package.HasReadme)
        {
            Readme = await GetReadmeHtmlStringOrNullAsync(Package.Id, packageVersion, cancellationToken);
        }

        ParsedReleaseNotes = ParseReleaseNotes();

        IconUrl = Package.HasEmbeddedIcon
            ? _url.GetPackageIconDownloadUrl(Package.Id, packageVersion)
            : Package.IconUrlString;

        if(!string.IsNullOrWhiteSpace(Package.LicenseExpression)) {
            LicenseExpressionUrl = $"https://licenses.nuget.org/{Uri.EscapeDataString(Package.LicenseExpression)}";
        }
        if(!string.IsNullOrWhiteSpace(Package.LicenseFile))
        {
            LicenseFileUrl = _url.GetPackageLicenseDownloadUrl(Package.Id, packageVersion);
            ParsedLicenseFile = await GetLicenseHtmlStringOrNullAsync(Package.Id, packageVersion, cancellationToken);
        }
        LicenseUrl = Package.LicenseUrlString;
        
        PackageDownloadUrl = _url.GetPackageDownloadUrl(Package.Id, packageVersion);
    }

    private static DeprecationModel ToDeprecationOrNull(Package package)
    {
        if (!package.IsDeprecated)
        {
            return null;
        }

        // Show the stored value as is if it was not written by BaGest and cannot be parsed.
        var alternatePackageVersionSpec = package.DeprecationAlternatePackageVersionRange == null
            ? null
            : VersionRange.TryParse(package.DeprecationAlternatePackageVersionRange, out var range)
                ? range.PrettyPrint()
                : package.DeprecationAlternatePackageVersionRange;

        return new DeprecationModel(
            ToDeprecationSummary(package.DeprecationReasons),
            package.DeprecationMessage,
            package.DeprecationAlternatePackageId,
            alternatePackageVersionSpec);
    }

    // Matches the wording used by nuget.org.
    private static string ToDeprecationSummary(PackageDeprecationReasons reasons)
    {
        var isLegacy = reasons.HasFlag(PackageDeprecationReasons.Legacy);
        var hasCriticalBugs = reasons.HasFlag(PackageDeprecationReasons.CriticalBugs);

        return (isLegacy, hasCriticalBugs) switch
        {
            (true, true) => "This package has been deprecated as it is legacy and has critical bugs.",
            (true, false) => "This package has been deprecated as it is legacy and is no longer maintained.",
            (false, true) => "This package has been deprecated as it has critical bugs.",
            _ => "This package has been deprecated.",
        };
    }

    private static List<DependencyGroupModel> ToDependencyGroups(Package package)
    {
        return package
            .Dependencies
            .GroupBy(d => d.TargetFramework)
            .Select(group =>
            {
                return new DependencyGroupModel
                {
                    Name = PrettifyTargetFramework(group.Key),
                    Dependencies = group
                        .Where(d => d.Id != null)
                        .Select(d => new DependencyModel
                        {
                            PackageId = d.Id,
                            VersionSpec = (d.VersionRange != null)
                                ? VersionRange.Parse(d.VersionRange).PrettyPrint()
                                : string.Empty
                        })
                        .ToList()
                };
            })
            .ToList();
    }

    private static string PrettifyTargetFramework(string targetFramework)
    {
        if (targetFramework == null) return "All Frameworks";

        NuGetFramework framework;
        try
        {
            framework = NuGetFramework.Parse(targetFramework);
        }
        catch (Exception)
        {
            return targetFramework;
        }

        string frameworkName;
        if (framework.Framework.Equals(FrameworkConstants.FrameworkIdentifiers.NetCoreApp,
            StringComparison.OrdinalIgnoreCase))
        {
            frameworkName = (framework.Version.Major >= 5)
                ? ".NET"
                : ".NET Core";
        }
        else if (framework.Framework.Equals(FrameworkConstants.FrameworkIdentifiers.NetStandard,
            StringComparison.OrdinalIgnoreCase))
        {
            frameworkName = ".NET Standard";
        }
        else if (framework.Framework.Equals(FrameworkConstants.FrameworkIdentifiers.Net,
            StringComparison.OrdinalIgnoreCase))
        {
            frameworkName = ".NET Framework";
        }
        else
        {
            frameworkName = framework.Framework;
        }

        var frameworkVersion = (framework.Version.Build == 0)
            ? framework.Version.ToString(2)
            : framework.Version.ToString(3);

        return $"{frameworkName} {frameworkVersion}";
    }

    private static List<VersionModel> ToVersions(IReadOnlyList<Package> packages, NuGetVersion selectedVersion)
    {
        return packages
            .Select(p => new VersionModel
            {
                Version = p.Version,
                Downloads = p.Downloads,
                Selected = p.Version == selectedVersion,
                IsDeprecated = p.IsDeprecated,
                LastUpdated = p.Published,
            })
            .OrderByDescending(m => m.Version)
            .ToList();
    }

    private async Task<HtmlString> GetReadmeHtmlStringOrNullAsync(
        string packageId,
        NuGetVersion packageVersion,
        CancellationToken cancellationToken)
    {
        await using var readmeStream = await _content.GetPackageReadmeStreamOrNullAsync(packageId, packageVersion, cancellationToken);
        if (readmeStream == null) return null;

        using var reader = new StreamReader(readmeStream);
        var readme = await reader.ReadToEndAsync(cancellationToken);

        var readmeHtml = Markdown.ToHtml(readme, MarkdownPipeline);
        return new HtmlString(readmeHtml);
    }

    private async Task<HtmlString> GetLicenseHtmlStringOrNullAsync(
        string packageId,
        NuGetVersion packageVersion,
        CancellationToken cancellationToken)
    {
        await using var licenseStream = await _content.GetPackageLicenseStreamOrNullAsync(packageId, packageVersion, cancellationToken);
        if (licenseStream == null) return null;

<<<<<<< HEAD
        var contentType = await _content.GetPackageLicenseContentTypeAsync(packageId, packageVersion, cancellationToken);
        if (contentType == null)
        {
            return null;
        }

        using var reader = new StreamReader(licenseStream);
        var license = await reader.ReadToEndAsync(cancellationToken);
        var licenseHtml = contentType switch
        {
            "text/markdown" => Markdown.ToHtml(license, MarkdownPipeline),
            "text/plain" => $"<pre>{WebUtility.HtmlEncode(license)}</pre>",
            _ => null
        };
=======
        using var reader = new StreamReader(licenseStream);
        var license = await reader.ReadToEndAsync(cancellationToken);

        var licenseHtml = Markdown.ToHtml(license, MarkdownPipeline);

>>>>>>> e9eae12 (Add license handling to package content and routes)
        return new HtmlString(licenseHtml);
    }

    private HtmlString ParseReleaseNotes()
    {
        if (string.IsNullOrWhiteSpace(Package.ReleaseNotes))
        {
            return HtmlString.Empty;
        }

        var releaseNotesHtml = Markdown.ToHtml(Package.ReleaseNotes, ReleaseNotesPipeline);
        return new HtmlString(releaseNotesHtml);
    }

    public class DependencyGroupModel
    {
        public string Name { get; set; }
        public IReadOnlyList<DependencyModel> Dependencies { get; set; }
    }

    // TODO: Convert this to records.
    public class DependencyModel
    {
        public string PackageId { get; set; }
        public string VersionSpec { get; set; }
    }

    // TODO: Convert this to records.
    public class VersionModel
    {
        public NuGetVersion Version { get; set; }
        public long Downloads { get; set; }
        public bool Selected { get; set; }
        public bool IsDeprecated { get; set; }
        public DateTime LastUpdated { get; set; }
    }

    /// <summary>
    /// The deprecation of the displayed package version.
    /// </summary>
    /// <param name="Summary">A sentence describing why the package is deprecated.</param>
    /// <param name="Message">Additional details provided by the package author, or null.</param>
    /// <param name="AlternatePackageId">The id of the package to use instead, or null.</param>
    /// <param name="AlternatePackageVersionSpec">The pretty-printed version range of the alternate package, or null if any version is allowed.</param>
    public record DeprecationModel(
        string Summary,
        string Message,
        string AlternatePackageId,
        string AlternatePackageVersionSpec);
}
