using AdoToolkit.Core.Reporting.Errors;
using AdoToolkit.Core.Reporting.TestFailures;
using AdoToolkit.Core.TestRuns;

namespace AdoToolkit;

// One AdoBuildTestError per error of each piped set, in the order of By error, then the errors of
// earlier builds that the build is known to be without. It reads the configuration for the error
// rules, the group languages and the known issues, and sends no request: Get-AdoBuildTestFailure
// read everything, so no connection is needed.
[Cmdlet(VerbsCommon.Get, "AdoBuildTestError", DefaultParameterSetName = "Default")]
[OutputType(typeof(AdoBuildTestError))]
public sealed class GetAdoBuildTestErrorCommand : AdoCmdletBase
{
    private AdoConfiguration? configuration;

    [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true)]
    [ValidateNotNull]
    public AdoBuildTestFailureSet? InputObject { get; set; }

    [Parameter] public SwitchParameter IncludeFlaky { get; set; }

    protected override void ProcessRecord() => RunLocal(() =>
    {
        AdoBuildTestFailureSet set = InputObject!;
        EnsureComplete(set);
        EnsureIdentifier(set, nameof(set.Build) + "." + nameof(set.Build.Id), set.Build.Id);
        EnsureIdentifier(set, nameof(set.Build) + "." + nameof(set.Build.Definition) + "." + nameof(set.Build.Definition.Id), set.Build.Definition.Id);
        if (configuration is null)
        {
            configuration = new ConfigurationStore().Load(MessageCulture);
            foreach (string warning in configuration.Warnings) WriteWarning(warning);
        }
        foreach (AdoBuildTestError error in BuildTestErrorReader.Read(set, new TestFailureReportOptions
        {
            SessionCulture = MessageCulture, GeneratedAt = DateTimeOffset.Now, IncludeFlaky = IncludeFlaky,
            ToolkitVersion = typeof(GetAdoBuildTestErrorCommand).Assembly.GetName().Version!.ToString(),
            ErrorRules = configuration.Reporting.ErrorRules, GroupLanguages = configuration.Reporting.GroupLanguages,
            KnownIssues = configuration.Reporting.KnownIssues,
        }))
            WriteObject(error);
    });
}