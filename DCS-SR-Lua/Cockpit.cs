using System;
using System.Runtime.InteropServices;

namespace Ciribob.DCS.SimpleRadio.Standalone.Lua
{
    /// <summary>
    /// Reads cockpit displays and parameters from a GameGUI hook, where DCS doesn't provide list_indication
    /// or get_param_handle (they're only in the Export environment).
    ///
    /// CockpitBase.dll can create a Lua state that has list_indication. We keep one and call it in there.
    /// Parameters use DCS's C API. The imports are in Native.cs.
    ///
    /// Only call from the simulation thread (onSimulationFrame), never from a coroutine or another thread.
    /// On failure the functions return nil and a message, so Lua can assert() them. They don't raise Lua errors,
    /// which would longjmp over managed frames.
    /// </summary>
    internal static unsafe class Cockpit
    {
        // DCS's cockpit Lua state: opened by the first read, until close()
        private static IntPtr _cockpitState;

        private static readonly Native.Register[] registry = [
            CreateRegister("list_indication", ListIndication),
            CreateRegister("list_cockpit_params", L => CallCockpit(L, "list_cockpit_params")),
            CreateRegister("get_param", GetParam),
            CreateRegister("close", Close)
        ];

        // require("srs.cockpit")
        [UnmanagedCallersOnly(EntryPoint = "luaopen_srs_cockpit")]
        public static int LuaOpen(IntPtr L)
        {
            var lua = new State(L);
            try
            {
                lua.Register("srs_cockpit", registry);
            }
            catch (Exception)
            {
                lua.Push(false);
            }
            return 1;
        }

        /// <summary>Lets a function throw: Lua gets nil and the message.</summary>
        private static Native.Register CreateRegister(string name, Native.LuaFunction function)
        {
            return State.CreateRegister(name, L =>
            {
                try
                {
                    return function(L);
                }
                catch (Exception e)
                {
                    Native.lua_pushnil(L);
                    new State(L).Push($"{name}: {e.Message}");
                    return 2;
                }
            });
        }

        /// <summary>list_indication(id) -> string, same as Export's ("" when there's no such display)</summary>
        private static int ListIndication(IntPtr L)
        {
            // DCS uses it as an unsigned index
            var id = Native.lua_tonumber(L, 1);
            if (Native.lua_type(L, 1) != Native.Types.LUA_TNUMBER || id is not (>= 0 and < 1024))
                throw new ArgumentException("the indicator id must be a number from 0 to 1023");

            return CallCockpit(L, "list_indication", id);
        }

        /// <summary>get_param(name) -> number or string, same as Export's get_param_handle(name):get()</summary>
        private static int GetParam(IntPtr L)
        {
            if (Native.lua_type(L, 1) != Native.Types.LUA_TSTRING)
                throw new ArgumentException("the parameter name must be a string");

            var parameter = Native.ed_cockpit_get_parameter_handle(Native.lua_tolstring(L, 1, out _));
            if (parameter == IntPtr.Zero)
                throw new InvalidOperationException("no such parameter");

            if (Native.ed_cockpit_parameter_value_to_number(parameter, out var number, 0) != 0)
            {
                Native.lua_pushnumber(L, number);
                return 1;
            }

            const int size = 1024;
            var text = stackalloc byte[size];
            if (Native.ed_cockpit_parameter_value_to_string(parameter, text, size) == 0)
                throw new InvalidOperationException("the parameter has no value");

            text[size - 1] = 0;
            var length = MemoryMarshal.CreateReadOnlySpanFromNullTerminated(text).Length;
            Native.lua_pushlstring(L, (IntPtr)text, (UIntPtr)length);
            return 1;
        }

        /// <summary>close() frees the cockpit state. Call it when a mission stops: the next read opens a new one.</summary>
        private static int Close(IntPtr L)
        {
            if (_cockpitState != IntPtr.Zero)
            {
                Native.ed_cockpit_close_lua_state(_cockpitState);
                _cockpitState = IntPtr.Zero;
            }

            return 0;
        }

        /// <summary>
        /// Calls a function in the cockpit state and returns its text to Lua. There are two stacks here: the call uses
        /// the cockpit state's, which is always put back as it was, and only the result goes on the caller's (L).
        /// </summary>
        private static int CallCockpit(IntPtr L, string function, double? argument = null)
        {
            if (_cockpitState == IntPtr.Zero)
            {
                // The argument is an optional name. DCS reads it, so it has to be passed.
                _cockpitState = Native.ed_cockpit_open_lua_state(IntPtr.Zero);
                if (_cockpitState == IntPtr.Zero)
                    throw new InvalidOperationException("DCS didn't open a cockpit Lua state");
            }

            var top = Native.lua_gettop(_cockpitState);
            try
            {
                Native.lua_getfield(_cockpitState, Native.LUA_GLOBALSINDEX, function);
                if (argument.HasValue)
                    Native.lua_pushnumber(_cockpitState, argument.Value);

                var status = Native.lua_pcall(_cockpitState, argument.HasValue ? 1 : 0, 1, 0);
                var text = Native.lua_tolstring(_cockpitState, -1, out var length);
                if (status != 0 || text == IntPtr.Zero)
                    throw new InvalidOperationException(Marshal.PtrToStringUTF8(text) ?? "no text returned");

                // as bytes, because display text isn't always valid UTF-8
                Native.lua_pushlstring(L, text, length);
                return 1;
            }
            finally
            {
                Native.lua_settop(_cockpitState, top);
            }
        }
    }
}
