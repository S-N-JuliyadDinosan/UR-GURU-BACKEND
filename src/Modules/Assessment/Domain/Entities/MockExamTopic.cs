namespace URGuru.Modules.Assessment.Domain.Entities;

public sealed class MockExamTopic
{
    public Guid MockExamTopicId { get; set; }
    public Guid? MockExamId { get; set; }
    public Guid? TopicId { get; set; }
    public decimal? QuestionWeight { get; set; }
    public DateTime? SelectedAt { get; set; }
}
