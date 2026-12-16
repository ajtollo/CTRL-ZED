namespace CtrlZed.Logic.Campaign
{
    /// <summary>Advisory comparison of the squad's Power against a stage's recommended Power.</summary>
    public enum PowerComparison
    {
        /// <summary>Player Power is under the recommendation. The stage is still playable.</summary>
        Below,

        /// <summary>Player Power is at or above the recommendation.</summary>
        Meets,
    }
}
