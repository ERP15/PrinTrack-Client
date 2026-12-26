namespace PrintTrack.Models
{
    public sealed class ServicePriceUpdateRequest
    {
        public string ServiceType { get; set; } = string.Empty;
        public string OptionKey { get; set; } = string.Empty;
        public decimal UnitPrice { get; set; }
    }
}
