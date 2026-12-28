using System;
using System.Runtime.InteropServices;

namespace Ciribob.DCS.SimpleRadio.Standalone.Lua
{
    // https://www.lua.org/manual/5.1/#index
    using lua_State = IntPtr;

    // While tempting, should NOT use the Charset.Ansi.
    // lua 'strings' are fairly loose, and the game looks to be using mainly UTF8.
    // We need to go through encoding to do the conversion to/from UTF16 instead.
    internal partial class Native
    {
        internal delegate int LuaFunction(lua_State luaState);

        internal struct Register
        {
            /// <summary>
            /// Function name
            /// </summary>
            public string name;
            /// <summary>
            /// Function delegate
            /// </summary>
            public LuaFunction function;
        }

        internal const int LUA_GLOBALSINDEX = -10002;

        internal enum Types
        {
            LUA_TNIL =		        0,
            LUA_TBOOLEAN =		    1,
            LUA_TLIGHTUSERDATA =    2,
            LUA_TNUMBER =		    3,
            LUA_TSTRING =		    4,
            LUA_TTABLE =		    5,
            LUA_TFUNCTION =		    6,
            LUA_TUSERDATA =		    7,
            LUA_TTHREAD =		    8
        }

        [LibraryImport("lua", StringMarshalling = StringMarshalling.Utf8)]
        internal static partial void lua_pushlstring(lua_State L, string buffer, UIntPtr len);

        // For text that is already bytes, and may not be valid UTF-8.
        [LibraryImport("lua")]
        internal static partial void lua_pushlstring(lua_State L, IntPtr buffer, UIntPtr len);

        [LibraryImport("lua")]
        internal static partial void lua_pushboolean(lua_State L, int b);
        [LibraryImport("lua")]
        internal static partial void lua_pushnil(lua_State L);

        [LibraryImport("lua")]
        internal static partial int lua_pushnumber(lua_State L, double d);
        [LibraryImport("lua")]
        internal static partial int lua_pushinteger(lua_State L, IntPtr d);

        [LibraryImport("lua", StringMarshalling = StringMarshalling.Utf8)]
        internal static partial void lua_getfield(lua_State L, int index, string k);

        [LibraryImport("lua")]
        internal static partial void lua_createtable(lua_State L, int narr, int nrec);

        [LibraryImport("lua")]
        internal static partial void lua_settable(lua_State L, int index);

        [LibraryImport("lua", StringMarshalling = StringMarshalling.Utf8)]
        internal static partial void lua_setfield(lua_State L, int index, string k);

        [LibraryImport("lua")]
        internal static partial void lua_pushcclosure(lua_State L, IntPtr function, int upvalues);
        [LibraryImport("lua")]
        internal static partial void lua_pushvalue(lua_State L, int idx);
        [LibraryImport("lua")]
        internal static partial void lua_rawget(lua_State L, int idx);
        [LibraryImport("lua")]
        internal static partial void lua_rawset(lua_State L, int idx);

        [LibraryImport("lua")]
        internal static partial Types lua_type(lua_State L, int idx);

        [LibraryImport("lua")]
        internal static partial int lua_gettop(lua_State L);
        [LibraryImport("lua")]
        internal static partial void lua_settop(lua_State L, int idx);

        [LibraryImport("lua")]
        internal static partial double lua_tonumber(lua_State L, int idx);
        [LibraryImport("lua")]
        internal static partial IntPtr lua_tolstring(lua_State L, int idx, out UIntPtr len);

        [LibraryImport("lua")]
        internal static partial int lua_pcall(lua_State L, int nargs, int nresults, int errfunc);

        #region CockpitBase
        // DCS's own functions. The parameter ones are in DCS World\API\include\Cockpit\ccParametersAPI.h, the state ones
        // aren't documented. DCS has already loaded CockpitBase.dll, and .NET keeps each address after the first call.
        [LibraryImport("CockpitBase")]
        internal static partial lua_State ed_cockpit_open_lua_state(IntPtr name);
        [LibraryImport("CockpitBase")]
        internal static partial void ed_cockpit_close_lua_state(lua_State L);

        [LibraryImport("CockpitBase")]
        internal static partial IntPtr ed_cockpit_get_parameter_handle(IntPtr name);
        [LibraryImport("CockpitBase")]
        internal static partial byte ed_cockpit_parameter_value_to_number(IntPtr parameter, out double value, byte interpolated);
        [LibraryImport("CockpitBase")]
        internal static unsafe partial byte ed_cockpit_parameter_value_to_string(IntPtr parameter, byte* buffer, uint size);
        #endregion CockpitBase

        #region Forbidden
        // These raise a Lua error, which jumps over managed frames and can crash DCS. They are only here so that nobody adds
        // them back. The same goes for lua_call and every other luaL_check*, luaL_opt* and luaL_*error.
        private const string Raises = "Raises a Lua error, which jumps over managed frames. ";

        [Obsolete(Raises + "Return a failure value and the reason.", true)]
        internal static int lua_error(lua_State L) => throw new NotSupportedException();

        [Obsolete(Raises + "Return a failure value and the reason.", true)]
        internal static int luaL_typerror(lua_State L, int narg, string tname) => throw new NotSupportedException();

        [Obsolete(Raises + "Use State.CheckString.", true)]
        internal static IntPtr luaL_checklstring(lua_State L, int narg, out UIntPtr len) => throw new NotSupportedException();

        [Obsolete(Raises + "Check lua_type, then use lua_tonumber.", true)]
        internal static IntPtr luaL_checkinteger(lua_State L, int narg) => throw new NotSupportedException();

        [Obsolete(Raises + "Check lua_type, then use lua_tonumber.", true)]
        internal static double luaL_checknumber(lua_State L, int narg) => throw new NotSupportedException();

        [Obsolete(Raises + "It does when a script uses the module's name for something else. Use State.Register.", true)]
        internal static void luaL_register(lua_State L, string libname, IntPtr l) => throw new NotSupportedException();
        #endregion Forbidden

        #region Macros
        internal static bool lua_istable(lua_State L, int idx)
        {
            return lua_type(L,  idx) ==  Types.LUA_TTABLE;
        }
        #endregion Macros
    }
}
