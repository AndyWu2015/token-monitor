namespace TokenMonitor.Services
{
    public sealed class UserSettings
    {
        public UserSettings()
        {
            PollIntervalSeconds = 60;
            AmountUnit = string.Empty;
            ConsumptionCompensation = 0m;
        }

        public int PollIntervalSeconds { get; set; }
        public string AmountUnit { get; set; }
        public decimal ConsumptionCompensation { get; set; }
        public double? Left { get; set; }
        public double? Top { get; set; }
    }
}
