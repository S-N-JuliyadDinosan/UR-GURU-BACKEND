using Microsoft.Extensions.DependencyInjection;
using URGuru.BuildingBlocks.Core;

namespace URGuru.Modules.QuestionBank;

public static class QuestionBankModule
{
    /// <summary>Foundation only. Register use cases, repositories, and EF DbContext here later.</summary>
    public static IServiceCollection AddQuestionBankModule(this IServiceCollection services)
    {
        services.AddSingleton(new ModuleInfo("QuestionBank", "R2", "questionbank"));
        return services;
    }
}
