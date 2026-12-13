namespace ComfyOrchestrator.MockComfy;

public sealed class MockComfyOptions
{
    public const string SectionName = "Mock";

    public int StepDelayMs { get; set; } = 50;
    public int TotalSteps { get; set; } = 10;
    public double TimeScale { get; set; } = 1.0;
    public long VramTotalBytes { get; set; } = 24L * 1024 * 1024 * 1024;
    public long VramFreeIdleBytes { get; set; } = 22L * 1024 * 1024 * 1024;
    public long VramFreeBusyBytes { get; set; } = 6L * 1024 * 1024 * 1024;
    public string SampleVideoPath { get; set; } = "Fixtures/sample.mp4";
    public string SampleImagePath { get; set; } = "Fixtures/sample.png";
}
