namespace LovePlus.Scenario
{
    public enum LovePlusRenewalSkinshipStage
    {
        Touch = 2,
        Romantic = 5,
        Kiss = 9
    }

    public readonly struct LovePlusRenewalSkinshipRequest
    {
        public LovePlusRenewalSkinshipRequest(string id, LovePlusRenewalSkinshipStage stage)
        {
            Id = id;
            Stage = stage;
        }

        public string Id { get; }
        public LovePlusRenewalSkinshipStage Stage { get; }
    }
}
