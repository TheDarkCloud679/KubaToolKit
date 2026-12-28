namespace KubaToolKit.Infrastructure;

/// Extension point: a new brick registers itself here (and is wired into the
/// Shell like the existing modules) instead of being folded into the Shell code.
public static class ToolModuleRegistry
{
    public static IReadOnlyList<IToolModule> CreateModules() =>
        new IToolModule[]
        {
            new Modules.Dashboard.DashboardModule(),
            new Modules.CloudWatchLogs.CloudWatchLogsModule(),
            new Modules.CloudTrail.CloudTrailModule(),
            new Modules.S3Explorer.S3ExplorerModule(),
            new Modules.Sqs.SqsModule(),
            new Modules.StepFunctions.StepFunctionsModule(),
            new Modules.ApiClient.ApiClientModule(),
            new Modules.AtlassianSearch.AtlassianSearchModule(),
            new Modules.Interpreter.InterpreterModule(),
            new Modules.Architecture.ArchitectureModule(),
            new Modules.SqlQueryBuilder.SqlQueryBuilderModule(),
        };
}
