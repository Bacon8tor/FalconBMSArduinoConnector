namespace FalconBMSArduinoConnector.Sim
{
    /// <summary>
    /// Which simulator FBAC reads from. Public and explicitly numbered because it is serialised
    /// into user_settings.xml; <see cref="Bms"/> must stay 0 so settings files written before DCS
    /// support still load as Falcon BMS.
    /// </summary>
    public enum SimBackend
    {
        Bms = 0,
        Dcs = 1,
    }
}
