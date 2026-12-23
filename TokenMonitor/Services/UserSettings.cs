namespace TokenMonitor.Services
{
    public sealed class UserSettings
    {
        public UserSettings()
        {
            PollIntervalSeconds = 60;
        }

        public int PollIntervalSeconds { get; set; }
        public double? Left { get; set; }
        public double? Top { get; set; }
    }
}
