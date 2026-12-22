using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Ciribob.DCS.SimpleRadio.Standalone.Lua
{
    /// <summary>
    /// Reads cockpit displays and parameters from a GameGUI hook, where DCS doesn't provide list_indication
    /// or get_param_handle (they're only in the Export environment).
    ///
    /// CockpitBase.dll's ed_cockpit_open_lua_state creates a Lua state with those functions registered. We keep one
    /// and call list_indication inside it. Parameters use the C API from DCS World\API\include\Cockpit\ccParametersAPI.h.
    ///
    /// Only call from the simulation thread (onSimulationFrame), never from a coroutine or another thread.
    /// Every function returns nil plus a message on failure: nothing here raises a Lua error, as that would
    /// longjmp over managed frames.
    /// </summary>
    internal static unsafe partial class Cockpit
    {
        private const string CockpitModule = "CockpitBase.dll";
        private const int LUA_GLOBALSINDEX = -10002;

        private static IntPtr _state;

        private static readonly Native.Register[] registry = [
            State.CreateRegister("available", Available),
            State.CreateRegister("list_indication", ListIndication),
            State.CreateRegister("list_cockpit_params", ListCockpitParams),
            State.CreateRegister("get_param", GetParam),
            State.CreateRegister("close", Close),
            new()
        ];

        [LibraryImport("kernel32", EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16)]
        private static partial IntPtr GetModuleHandle(string name);

        [LibraryImport("lua")]
        private static partial int lua_pcall(IntPtr L, int nargs, int nresults, int errfunc);

        [LibraryImport("lua")]
        private static partial void lua_settop(IntPtr L, int index);

        [LibraryImport("lua")]
        private static partial int lua_gettop(IntPtr L);

        [LibraryImport("lua")]
        private static partial IntPtr lua_tolstring(IntPtr L, int index, out UIntPtr len);

        [LibraryImport("lua")]
        private static partial double lua_tonumber(IntPtr L, int index);

        [LibraryImport("lua", EntryPoint = "lua_pushlstring")]
        private static partial void lua_pushbytes(IntPtr L, IntPtr buffer, UIntPtr len);

        [UnmanagedCallersOnly(EntryPoint = "luaopen_srs_cockpit")]
        public static int LuaOpen(IntPtr stateIn)
        {
            try
            {
                new State(stateIn).Register("srs_cockpit", registry);
                return 1;
            }
            catch (Exception e)
            {
                return Fail(stateIn, e.Message);
            }
        }

        /// <summary>available() -> true, or nil and what's missing</summary>
        private static int Available(IntPtr L)
        {
            try
            {
                string[] needed =
                [
                    "ed_cockpit_open_lua_state", "ed_cockpit_close_lua_state", "ed_cockpit_get_parameter_handle",
                    "ed_cockpit_parameter_value_to_number", "ed_cockpit_parameter_value_to_string"
                ];
                foreach (var name in needed)
                {
                    if (Export(name) == IntPtr.Zero)
                        return Fail(L, $"{name} not found in {CockpitModule}");
                }

                Native.lua_pushboolean(L, 1);
                return 1;
            }
            catch (Exception e)
            {
                return Fail(L, e.Message);
            }
        }

        /// <summary>list_indication(id) -> string, same as Export's ("" when there's no such display)</summary>
        private static int ListIndication(IntPtr L)
        {
            try
            {
                if (Native.lua_type(L, 1) != Native.Types.LUA_TNUMBER)
                    return Fail(L, "list_indication: indicator id must be a number");

                var id = lua_tonumber(L, 1);
                // DCS converts it to an unsigned index
                if (!(id >= 0 && id < 1024))
                    return Fail(L, "list_indication: indicator id out of range");

                return CallCockpit(L, "list_indication", id);
            }
            catch (Exception e)
            {
                return Fail(L, e.Message);
            }
        }

        /// <summary>list_cockpit_params() -> string, same as Export's</summary>
        private static int ListCockpitParams(IntPtr L)
        {
            try
            {
                return CallCockpit(L, "list_cockpit_params", null);
            }
            catch (Exception e)
            {
                return Fail(L, e.Message);
            }
        }

        /// <summary>get_param(name) -> number or string, same as Export's get_param_handle(name):get()</summary>
        private static int GetParam(IntPtr L)
        {
            try
            {
                if (Native.lua_type(L, 1) != Native.Types.LUA_TSTRING)
                    return Fail(L, "get_param: name must be a string");

                var getHandle = (delegate* unmanaged<IntPtr, IntPtr>)Export("ed_cockpit_get_parameter_handle");
                var toNumber = (delegate* unmanaged<IntPtr, double*, byte, byte>)Export("ed_cockpit_parameter_value_to_number");
                var toString = (delegate* unmanaged<IntPtr, byte*, uint, byte>)Export("ed_cockpit_parameter_value_to_string");
                if (getHandle == null || toNumber == null || toString == null)
                    return Fail(L, $"parameter functions not found in {CockpitModule}");

                // Lua strings are null terminated
                var handle = getHandle(lua_tolstring(L, 1, out _));
                if (handle == IntPtr.Zero)
                    return Fail(L, "get_param: no handle");

                double number = 0;
                if (toNumber(handle, &number, 0) != 0)
                {
                    Native.lua_pushnumber(L, number);
                    return 1;
                }

                const int size = 1024;
                var buffer = stackalloc byte[size];
                buffer[0] = 0;
                if (toString(handle, buffer, size) == 0)
                    return Fail(L, "get_param: no value");

                buffer[size - 1] = 0;
                var text = MemoryMarshal.CreateReadOnlySpanFromNullTerminated(buffer);
                lua_pushbytes(L, (IntPtr)buffer, (UIntPtr)text.Length);
                return 1;
            }
            catch (Exception e)
            {
                return Fail(L, e.Message);
            }
        }

        /// <summary>close() frees the state. The next call opens a new one, so call this when a mission stops.</summary>
        private static int Close(IntPtr L)
        {
            try
            {
                if (_state != IntPtr.Zero)
                {
                    var close = (delegate* unmanaged<IntPtr, void>)Export("ed_cockpit_close_lua_state");
                    var state = _state;
                    _state = IntPtr.Zero;
                    if (close != null)
                        close(state);
                }

                return 0;
            }
            catch (Exception e)
            {
                return Fail(L, e.Message);
            }
        }

        private static int CallCockpit(IntPtr L, string function, double? argument)
        {
            if (_state == IntPtr.Zero)
            {
                var open = (delegate* unmanaged<IntPtr, IntPtr>)Export("ed_cockpit_open_lua_state");
                if (open == null)
                    return Fail(L, $"ed_cockpit_open_lua_state not found in {CockpitModule}");

                // The argument is a name for the state. It's read, so it must be null and not left out.
                _state = open(IntPtr.Zero);
                if (_state == IntPtr.Zero)
                    return Fail(L, "ed_cockpit_open_lua_state failed");
            }

            var top = lua_gettop(_state);
            try
            {
                Native.lua_getfield(_state, LUA_GLOBALSINDEX, function);
                if (Native.lua_type(_state, -1) != Native.Types.LUA_TFUNCTION)
                    return Fail(L, $"{function} isn't in the cockpit Lua state");

                var arguments = 0;
                if (argument.HasValue)
                {
                    Native.lua_pushnumber(_state, argument.Value);
                    arguments = 1;
                }

                var status = lua_pcall(_state, arguments, 1, 0);
                // copy the bytes across as they are: display text isn't always valid UTF-8
                var text = lua_tolstring(_state, -1, out var length);

                if (status != 0)
                    return Fail(L, $"{function}: {(text == IntPtr.Zero ? "error " + status : Marshal.PtrToStringUTF8(text, (int)length))}");
                if (text == IntPtr.Zero)
                    return Fail(L, $"{function} didn't return a string");

                lua_pushbytes(L, text, length);
                return 1;
            }
            finally
            {
                lua_settop(_state, top);
            }
        }

        private static IntPtr Export(string name)
        {
            // Never load it ourselves: if DCS hasn't, there's no cockpit to read.
            var module = GetModuleHandle(CockpitModule);
            return module != IntPtr.Zero && NativeLibrary.TryGetExport(module, name, out var address) ? address : IntPtr.Zero;
        }

        private static int Fail(IntPtr L, string message)
        {
            Native.lua_pushnil(L);
            fixed (byte* bytes = Encoding.UTF8.GetBytes(message + "\0"))
            {
                lua_pushbytes(L, (IntPtr)bytes, (UIntPtr)Encoding.UTF8.GetByteCount(message));
            }

            return 2;
        }
    }
}
