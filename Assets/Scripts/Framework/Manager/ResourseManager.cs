using FairyGUI;
using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.SceneManagement;
using System.Collections.Generic;

namespace GameFramework
{
    public class ResourceManager : Singleton<ResourceManager>
    {
        public static Action<string, byte[]> OnFBLoadedHandle = null;
        private IDictionary<string, int> _pkgMap = new Dictionary<string, int>();

        public async Task Init()
        {
            await ResourceManager.Instance.LoadFairyGUIPackage("Common");

            NTexture.CustomDestroyMethod += (Texture t) =>
            {
                var name = t.name;
                Addressables.Release(t);
                // Debug.Log("release C# :" + name);
                Log.Debug(".... release addressable: " + t.name);
            };

            NAudioClip.CustomDestroyMethod += (AudioClip t) =>
            {
                var name = t.name;
                Addressables.Release(t);
                // Debug.Log("release C# :" + name);
                Log.Debug(".... release addressable: " + t.name);
            };
        }

        public void ReleaseFGUIPackage(string packageName)
        {
            bool isHave = this._pkgMap.TryGetValue(packageName, out int count);

            if (isHave && count > 1)
            {
                this._pkgMap[packageName] = this._pkgMap[packageName] - 1;
            }
            else
            {
                Log.Debug($"release fagui package:{packageName}");
                this._pkgMap.Remove(packageName);
                UIPackage.RemovePackage(packageName);
            }
        }

        public async Task LoadFairyGUIPackage(string packageName)
        {

            bool isHave = this._pkgMap.TryGetValue(packageName, out int count);

            if (isHave == false || count < 1)
            {
                //没有缓存，加载
                string address = packageName + "_fui.bytes";
                var pkgAsset = await Addressables.LoadAssetAsync<TextAsset>(packageName + "/" + address).Task;
                UIPackage.AddPackage(
                    pkgAsset.bytes,
                    packageName,
                    async (string name, string extension, Type type, PackageItem ite) =>
                    {
                        Log.Debug($"{packageName + "/" + name}, {extension}, {type}, {ite}");
                        if (type == typeof(Texture))
                        {
                            Texture t = await Addressables.LoadAssetAsync<Texture>(packageName + "/" + name + extension).Task;
                            ite.owner.SetItemAsset(ite, t, DestroyMethod.Custom);
                        }
                        else if (type == typeof(AudioClip))
                        {
                            AudioClip t = await Addressables.LoadAssetAsync<AudioClip>(packageName + "/" + name + extension).Task;
                            ite.owner.SetItemAsset(ite, t, DestroyMethod.Custom);
                        }
                    });
                Log.Debug($"加载完成FGUI包{packageName}");
                Addressables.Release(pkgAsset);
                this._pkgMap[packageName] = 1;
            }
            else
            {
                this._pkgMap[packageName] = this._pkgMap[packageName] + 1;
            }
        }

        public async Task<AsyncOperation> LoadScene(string sceneName, LoadSceneMode mode, Action<float> update, bool isActiveOnLoaded = true)
        {
            // 场景不在 Addressables 组内，走 Unity 内置场景加载
            var op = SceneManager.LoadSceneAsync(sceneName, mode);
            if (op == null)
            {
                Log.Error($"加载场景失败: {sceneName}");
                return null;
            }

            op.allowSceneActivation = isActiveOnLoaded;

            var tcs = new TaskCompletionSource<AsyncOperation>();
            var _update = GlobalMonoBehavior.Instance.AddUpdate(e: () =>
            {
                update?.Invoke(op.progress);
            });

            op.completed += _ =>
            {
                GlobalMonoBehavior.Instance.RemoveUpdate(_update);
                tcs.TrySetResult(op);
            };

            return await tcs.Task;
        }

        public Task<AsyncOperation> UnloadScene(string sceneName)
        {
            var op = SceneManager.UnloadSceneAsync(sceneName);
            var tcs = new TaskCompletionSource<AsyncOperation>();
            if (op == null)
            {
                tcs.TrySetResult(null);
                return tcs.Task;
            }
            op.completed += _ => tcs.TrySetResult(op);
            return tcs.Task;
        }

        public void UnloadSceneByName(string sceneName)
        {
            SceneManager.UnloadSceneAsync(sceneName);
        }

        public async Task<GameObject> LoadPrefab(string address)
        {
            var res = await Addressables.LoadAssetAsync<GameObject>(address).Task;

            return res;
        }


        public async Task<TextAsset> LoadTextAsset(string address)
        {
            var res = await Addressables.LoadAssetAsync<TextAsset>(address).Task;

            return res;
        }

        [Serializable]
        private class JsonList<T>
        {
            public T[] items;
        }

        public async Task<T[]> LoadJsonArray<T>(string address)
        {
            var res = await Addressables.LoadAssetAsync<TextAsset>(address).Task;
            var text = res.text.TrimStart('\uFEFF', ' ', '\r', '\n', '\t');
            var wrapper = JsonUtility.FromJson<JsonList<T>>("{\"items\":" + text + "}");
            return wrapper.items;
        }

        public async Task<Sprite> LoadSprite(string address)
        {
            var res = await Addressables.LoadAssetAsync<Sprite>(address).Task;

            return res;
        }

        public async Task<Font> LoadFont(string address)
        {
            var res = await Addressables.LoadAssetAsync<Font>(address).Task;

            return res;
        }

        public void ReleaseAddressGO(UnityEngine.Object go)
        {
            Addressables.Release(go);
        }


        public string GetStatusSummary()
        {
            return "";
        }
    }
}