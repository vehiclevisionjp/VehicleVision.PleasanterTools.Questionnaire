namespace VehicleVision.PleasanterTools.Questionnaire.Core.Definitions;

/// <summary>単一選択の回答に応じて追加する平文。</summary>
public sealed record AutoReplyConditionalBody(string QuestionId, string ChoiceValue, LocalizedText? Text)
{
    /// <summary>選択肢が一致しない場合や設問に回答がない場合の追記。</summary>
    public LocalizedText? OtherwiseText { get; init; }

    /// <summary>現在の定義に一意の選択肢がある場合に、その設問を返す。</summary>
    public Question? FindQuestion(SurveyDefinition definition)
    {
        if (string.IsNullOrWhiteSpace(QuestionId) || string.IsNullOrWhiteSpace(ChoiceValue))
        {
            return null;
        }

        var question = definition.FindQuestion(QuestionId);
        if (question?.Type is not (QuestionType.Radio or QuestionType.Dropdown)
            || question.Choices.IsDefaultOrEmpty)
        {
            return null;
        }

        var choices = question.Choices
            .Where(choice => string.Equals(choice.Value, ChoiceValue, StringComparison.Ordinal))
            .Take(2)
            .ToArray();
        return choices.Length == 1 && !choices[0].IsOther ? question : null;
    }
}
