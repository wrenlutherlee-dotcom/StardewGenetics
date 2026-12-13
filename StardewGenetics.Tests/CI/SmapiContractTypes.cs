// 仅供无游戏程序集的 CI 编译真实 GMCM 接口；不模拟 SMAPI 运行行为。
#if CORE_TESTS_ONLY
namespace StardewModdingAPI;

public interface IManifest { }
public enum SButton { None }
#endif
