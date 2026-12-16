// CI-RG353V: small switches. LogoTime: the start-up logo screens (Tribute, Dotemu, FMOD: 12 s + fades on every
// launch) are shortened to a flash; CI_LOGOS=1 keeps the original durations.
namespace CiHelpers
{
    public static class CiMisc
    {
        static readonly bool keepLogos = System.Environment.GetEnvironmentVariable("CI_LOGOS") == "1";
        public static float LogoTime(float seconds) => keepLogos ? seconds : 0.05f;
    }
}
