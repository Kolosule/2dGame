using Fusion.Editor;
using NUnit.Framework;
using UnityEditor;
using NetworkProjectConfig = Fusion.NetworkProjectConfig;
using NetworkProjectConfigAsset = Fusion.NetworkProjectConfigAsset;

public class FusionReplicationConfigurationTests
{
    private const string ConfigAssetPath =
        "Assets/Photon/Fusion/Resources/NetworkProjectConfig.fusion";

    [Test]
    public void CommittedFusionConfigFile_EnablesSchedulingAndAreaOfInterest()
    {
        NetworkProjectConfig config = NetworkProjectConfigImporter.LoadConfigFromFile(ConfigAssetPath);

        Assert.IsNotNull(config);
        Assert.IsNotNull(config.Simulation);
        Assert.IsTrue(
            config.Simulation.SchedulingEnabled,
            "Committed NetworkProjectConfig.fusion must enable Fusion replication scheduling.");
        Assert.IsTrue(
            config.Simulation.AreaOfInterestEnabled,
            "Committed NetworkProjectConfig.fusion must enable Fusion Area of Interest.");
    }

    [Test]
    public void ImportedGlobalFusionConfig_EnablesSchedulingAndAreaOfInterest()
    {
        NetworkProjectConfigAsset asset =
            AssetDatabase.LoadAssetAtPath<NetworkProjectConfigAsset>(ConfigAssetPath);
        Assert.IsNotNull(asset, "NetworkProjectConfig.fusion must import as NetworkProjectConfigAsset.");
        Assert.IsNotNull(asset.Config);
        Assert.IsNotNull(asset.Config.Simulation);
        Assert.IsTrue(asset.Config.Simulation.SchedulingEnabled);
        Assert.IsTrue(asset.Config.Simulation.AreaOfInterestEnabled);

        NetworkProjectConfig.UnloadGlobal();
        NetworkProjectConfig globalConfig = NetworkProjectConfig.Global;
        Assert.IsNotNull(globalConfig);
        Assert.IsNotNull(globalConfig.Simulation);
        Assert.IsTrue(globalConfig.Simulation.SchedulingEnabled);
        Assert.IsTrue(globalConfig.Simulation.AreaOfInterestEnabled);
    }
}
