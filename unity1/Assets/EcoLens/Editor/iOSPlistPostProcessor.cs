#if UNITY_IOS
using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

namespace EcoLens.Editor
{
    /// <summary>
    /// Ensures generated Xcode Info.plist includes local network usage permission
    /// for communicating with the local Flask backend over Wi-Fi on iOS 14+.
    /// </summary>
    public static class iOSPlistPostProcessor
    {
        [PostProcessBuild(999)]
        public static void OnPostProcessBuild(BuildTarget target, string pathToBuiltProject)
        {
            if (target != BuildTarget.iOS)
            {
                return;
            }

            ConfigureInfoPlist(pathToBuiltProject);
            DisableUserScriptSandboxing(pathToBuiltProject);
        }

        private static void ConfigureInfoPlist(string pathToBuiltProject)
        {
            string plistPath = Path.Combine(pathToBuiltProject, "Info.plist");
            if (!File.Exists(plistPath))
            {
                return;
            }

            var plist = new PlistDocument();
            plist.ReadFromFile(plistPath);
            PlistElementDict rootDict = plist.root;

            if (rootDict["NSLocalNetworkUsageDescription"] == null)
            {
                rootDict.SetString(
                    "NSLocalNetworkUsageDescription",
                    "EcoLens connects to your local EcoLens backend server over Wi-Fi to analyze scanned waste items.");
            }

            PlistElementDict atsDict = rootDict["NSAppTransportSecurity"]?.AsDict()
                ?? rootDict.CreateDict("NSAppTransportSecurity");
            atsDict.SetBoolean("NSAllowsLocalNetworking", true);
            atsDict.SetBoolean("NSAllowsArbitraryLoads", true);

            plist.WriteToFile(plistPath);
        }

        private static void DisableUserScriptSandboxing(string pathToBuiltProject)
        {
            string pbxPath = PBXProject.GetPBXProjectPath(pathToBuiltProject);
            if (!File.Exists(pbxPath))
            {
                return;
            }

            var pbx = new PBXProject();
            pbx.ReadFromFile(pbxPath);

            string[] targetGuids =
            {
                pbx.ProjectGuid(),
                pbx.GetUnityMainTargetGuid(),
                pbx.GetUnityFrameworkTargetGuid(),
                pbx.GetUnityMainTestTargetGuid()
            };

            foreach (string targetGuid in targetGuids)
            {
                if (string.IsNullOrEmpty(targetGuid))
                {
                    continue;
                }

                pbx.SetBuildProperty(targetGuid, "ENABLE_USER_SCRIPT_SANDBOXING", "NO");
                pbx.SetBuildProperty(targetGuid, "ENABLE_MODULE_VERIFIER", "NO");
                pbx.SetBuildProperty(targetGuid, "CLANG_WARN_QUOTED_INCLUDE_IN_FRAMEWORK_HEADER", "NO");
            }

            pbx.WriteToFile(pbxPath);

            // Unity 6's Bee/Stevedore inside GameAssembly's Run Script requires XDG_CACHE_HOME
            // when invoked from Xcode GUI, where XDG_CACHE_HOME is unset.
            string pbxText = File.ReadAllText(pbxPath);
            const string targetSnippet = "shellScript = \"export BEE_CACHE_BEHAVIOUR=\\\"RW\\\"";
            const string replacementSnippet = "shellScript = \"export XDG_CACHE_HOME=\\\"${XDG_CACHE_HOME:-$HOME/Library/Caches}\\\"\\nexport BEE_CACHE_BEHAVIOUR=\\\"RW\\\"";
            if (!pbxText.Contains("XDG_CACHE_HOME") && pbxText.Contains(targetSnippet))
            {
                File.WriteAllText(pbxPath, pbxText.Replace(targetSnippet, replacementSnippet));
            }
        }
    }
}
#endif
