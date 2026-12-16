using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using WotR.Testing.InGame;
using Xunit;

namespace InGameTests;

[Trait("WotrMode","ingame")]
[Collection("In-game")]
public sealed class MenuProbe
{
    readonly InGameFixture game;
    public MenuProbe(InGameFixture game) => this.game = game;

    static Type Resolve(string assembly, string name) =>
        AppDomain.CurrentDomain.GetAssemblies().Single(a=>a.GetName().Name==assembly).GetType(name,true);

    static object Read(object o, string name)
    {
        if(o==null) return null;
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        for(var t=o.GetType(); t!=null; t=t.BaseType)
        {
            var p=t.GetProperty(name,flags|BindingFlags.DeclaredOnly);
            if(p!=null) return p.GetValue(o);
            var f=t.GetField(name,flags|BindingFlags.DeclaredOnly);
            if(f!=null) return f.GetValue(o);
        }
        throw new MissingMemberException(o.GetType().Name,name);
    }

    [Fact]
    public Task VerifyMenu() => game.OnMainThread(async context=>{
        Assert.True(Application.isBatchMode);
        var viewType=Resolve("Assembly-CSharp","Kingmaker.UI.MVVM._PCView.ChoseControllerMode.ChoseControllerModeWindowView");
        var gameType=Resolve("Assembly-CSharp","Kingmaker.Game");
        // Only diagnose a stalled splash inside a disposable pair profile.
        var home=Environment.GetEnvironmentVariable("WOTR_PAIR_HOME");
        if(home!=null && home.StartsWith("WotR Pair ",StringComparison.Ordinal) &&
            System.IO.Path.GetFileName(Application.persistentDataPath)==home &&
            Environment.GetEnvironmentVariable("WOTR_PAIR_DIR") is string folder &&
            System.IO.File.Exists(System.IO.Path.Combine(folder, "startup-diagnostic")))
        {
            var type=Resolve("Assembly-CSharp","Kingmaker.UI.MainMenuUI.SplashScreenController");
            var splash=UnityEngine.Object.FindObjectOfType(type);
            if(splash!=null)
            {
                bool active=(bool)Read(splash,"m_Enabled"), first=(bool)Read(splash,"m_FirstTime");
                Debug.Log($"Paired audit splash active={active} first={first}");
                if(active && !first)
                {
                    type.GetMethod("Complete",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic)
                        .Invoke(splash,null);
                    Debug.Log("Paired audit used normal splash dismissal");
                }
            }
        }
        bool selected=false, posted=false, ran=false;
        var clock=System.Diagnostics.Stopwatch.StartNew();
        while(clock.Elapsed.TotalSeconds<24)
        {
            if(!selected)
            {
                var view=UnityEngine.Object.FindObjectOfType(viewType);
                var vm=view==null?null:Read(view,"ViewModel");
                if(vm!=null)
                {
                    selected=true;
                    vm.GetType().GetMethod("SetKeyboardMode",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).Invoke(vm,null);
                    Debug.Log("Paired audit selected keyboard");
                }
            }
            var instance=gameType.GetProperty("Instance").GetValue(null);
            var menu=Read(Read(instance,"RootUiContext"),"MainMenuVM");
            if(menu!=null)
            {
                if(Environment.GetEnvironmentVariable("WOTR_PAIR_SINGLE")=="1")
                {
                    if(AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "WOTRMultiplayer"))
                        throw new InvalidOperationException("Multiplayer assembly present in single-player control");
                    return;
                }
                if(!posted)
                {
                    var accessor=Resolve("WOTRMultiplayer","WOTRMultiplayer.UI.MainThreadAccessor");
                    accessor.GetMethod("Post").Invoke(Activator.CreateInstance(accessor),new object[]{(Action)(()=>{context.AssertMainThread();ran=true;})});
                    posted=true;
                }
                if(ran){Debug.Log("Paired audit menu and dispatch verified");return;}
            }
            await context.NextFrame();
        }
        throw new TimeoutException($"Menu unavailable selected={selected} posted={posted} dispatched={ran}");
    });
}
