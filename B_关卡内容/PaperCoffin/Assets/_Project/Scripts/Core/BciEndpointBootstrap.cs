using System;
using System.Collections.Generic;
using System.IO;
using PaperCoffin.EEG;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PaperCoffin.Game.Core
{
    /// <summary>
    /// 可选的真实脑机桥接入。
    ///
    /// 默认：场景里是 MockStressSource（无设备也能玩）。
    /// 若在游戏目录或 persistentDataPath 放 bci_endpoint.json：
    ///     {"host":"10.11.1.216","port":9000}
    /// 启动后会把 StressDirector 的数据源切到 TcpStressSource。
    /// 连不上时 StressDirector 会自动回落到 fallbackStress，不会卡住玩法。
    /// </summary>
    public static class BciEndpointBootstrap
    {
        private const string FileName = "bci_endpoint.json";
        private const int DefaultPort = 9000;

        [Serializable]
        private sealed class Endpoint
        {
            public string host;
            public int port;
        }

        private static TcpStressSource _tcpSource;
        private static Endpoint _endpoint;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            _endpoint = LoadEndpoint();
            if (_endpoint == null)
            {
                return;
            }

            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Apply();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            Apply();
        }

        private static void Apply()
        {
            if (_endpoint == null)
            {
                return;
            }

            var director = UnityEngine.Object.FindFirstObjectByType<StressDirector>();
            if (director == null)
            {
                return;
            }

            if (_tcpSource == null)
            {
                var go = new GameObject("TcpStressSource");
                UnityEngine.Object.DontDestroyOnLoad(go);
                _tcpSource = go.AddComponent<TcpStressSource>();
                _tcpSource.Configure(_endpoint.host, _endpoint.port > 0 ? _endpoint.port : DefaultPort);
                _tcpSource.Connect();
                Debug.Log("[EEG] 真实脑机桥已启用：" + _tcpSource.Endpoint);
            }

            director.UseSource(_tcpSource);
            Debug.Log("[EEG] 数据源=" + director.Source.GetType().Name +
                      " mode=" + director.ModeDescription);
        }

        private static Endpoint LoadEndpoint()
        {
            var paths = new List<string>
            {
                Path.Combine(Application.persistentDataPath, FileName)
            };

            // Windows: <Game>_Data 的上一级；macOS: PaperCoffin.app/Contents 的上一级 = .app，
            // 再上一级是 .app 所在目录。三个位置都查，方便分发时把配置和包放在一起。
            var dataDir = new DirectoryInfo(Application.dataPath);
            if (dataDir.Parent != null)
            {
                paths.Add(Path.Combine(dataDir.Parent.FullName, FileName));
                if (dataDir.Parent.Parent != null)
                {
                    paths.Add(Path.Combine(dataDir.Parent.Parent.FullName, FileName));
                }
            }

            foreach (var path in paths)
            {
                if (!File.Exists(path))
                {
                    continue;
                }

                try
                {
                    var endpoint = JsonUtility.FromJson<Endpoint>(File.ReadAllText(path));
                    if (endpoint != null && !string.IsNullOrWhiteSpace(endpoint.host))
                    {
                        Debug.Log("[EEG] 读取脑机桥配置：" + path + " -> " +
                                  endpoint.host + ":" + endpoint.port);
                        return endpoint;
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[EEG] 脑机桥配置读取失败：" + path + " / " + e.Message);
                }
            }

            return null;
        }
    }
}
