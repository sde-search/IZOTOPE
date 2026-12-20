using System.Globalization;
using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics.Ai;

namespace Izotope.Server.Features.Mechanics.Ai;

/// <summary>Формирует JSON ответа статуса механики ai.</summary>
public static class AiStatusDescriber
{
    public static object DescribeStatus(
        long entityId,
        IReadOnlyList<GameProperty> attached,
        AiState state)
    {
        var hasAi = AiEndpointRules.HasAiProperty(attached);
        var automatable = attached
            .Where(property => property.Automatable)
            .Select(property => new
            {
                id = property.Id,
                title = property.Title,
                reader = property.Reader,
            })
            .ToList();
        var actions = new List<string> { "fly_to", "wait" };
        if (attached.Any(property => property.Automatable
            && PropertyRules.NormalizeKey(property.Reader)
                .StartsWith("mining.", StringComparison.Ordinal)))
        {
            actions.Add("mine");
        }

        var steps = state.Program?.Steps;
        var current = steps != null
            && state.StepIndex >= 0
            && state.StepIndex < steps.Count
            ? steps[state.StepIndex]
            : null;

        return new
        {
            entityId = entityId.ToString(CultureInfo.InvariantCulture),
            hasAiProperty = hasAi,
            program = state.Program,
            enabled = state.Enabled,
            status = state.Status,
            message = state.Message,
            stepIndex = state.StepIndex,
            stepsTotal = steps?.Count ?? 0,
            currentStep = current,
            lastTickTurn = state.LastTickTurn,
            automatableProperties = automatable,
            availableActions = actions,
        };
    }
}
