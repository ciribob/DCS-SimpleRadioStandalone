using Ciribob.DCS.SimpleRadio.Standalone.Common.Network;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Ciribob.DCS.SimpleRadio.Standalone.Lua
{
    // Thin lua wrapper over the Native API, to handle the .NET/raw conversions.
    internal struct State
    {
        public IntPtr Handle { get; }

        public sealed class TableBuilder : IDisposable
        {
            State State { get; }
            public TableBuilder(State state, int arrayCount, int kvCount)
            {
                State = state;
                Native.lua_createtable(State.Handle, arrayCount, kvCount);
            }

            public TableBuilder AddField(string name, string value)
            {
                State.Push(value);
                State.SetField(-2, name);
                return this;
            }

            public TableBuilder AddField(string name, bool value)
            {
                State.Push(value);
                State.SetField(-2, name);
                return this;
            }

            public TableBuilder AddField(string name, int value)
            {
                State.Push(value);
                State.SetField(-2, name);
                return this;
            }

            public TableBuilder AddField(string name, double value)
            {
                State.Push(value);
                State.SetField(-2, name);
                return this;
            }

            public void Dispose()
            {
                // No op, just used for scoping.
            }
        }

        public static Native.Register CreateRegister(string name, Native.LuaFunction func)
        {
            return new()
            {
                name = name,
                function = func
            };
        }

        public State(IntPtr state)
        {
            Handle = state;
        }

        /// <summary>
        /// Pushes a table with the functions, for luaopen_* to return. It's also in the global of that name, as with
        /// luaL_register, unless a script already uses the name for something else.
        /// </summary>
        public void Register(string name, IEnumerable<Native.Register> registrar)
        {
            Push(name);
            Native.lua_rawget(Handle, Native.LUA_GLOBALSINDEX);
            var existing = Native.lua_type(Handle, -1);
            if (existing != Native.Types.LUA_TTABLE)
            {
                Native.lua_settop(Handle, -2);
                Native.lua_createtable(Handle, 0, 0);
            }

            foreach (var entry in registrar)
            {
                // the delegates are in static fields, so the pointers stay valid
                Native.lua_pushcclosure(Handle, Marshal.GetFunctionPointerForDelegate(entry.function), 0);
                SetField(-2, entry.name);
            }

            if (existing == Native.Types.LUA_TNIL)
            {
                Push(name);
                Native.lua_pushvalue(Handle, -2);
                Native.lua_rawset(Handle, Native.LUA_GLOBALSINDEX);
            }
        }

        /// <summary>The argument as text. Throws if it isn't: only call it where that is caught.</summary>
        public string CheckString(int arg)
        {
            // numbers count as text, as always in Lua
            if (Native.lua_type(Handle, arg) is not (Native.Types.LUA_TSTRING or Native.Types.LUA_TNUMBER))
                throw new ArgumentException($"argument {arg} must be a string");

            var bytes = Native.lua_tolstring(Handle, arg, out var len);
            return Marshal.PtrToStringUTF8(bytes, (int)len);
        }

        public void Push(string value)
        {
            if (value != null)
            {
                Native.lua_pushlstring(Handle, value, (UIntPtr)Encoding.UTF8.GetByteCount(value));
            }
            else
            {
                Native.lua_pushnil(Handle);
            }
        }

        public void Push(bool value)
        {
            Native.lua_pushboolean(Handle, value ? 1 : 0);
        }

        public void Push(int value)
        {
            Native.lua_pushinteger(Handle, value);
        }

        public void Push(double value)
        {
            Native.lua_pushnumber(Handle, value);
        }

        public bool IsTable(int index)
        {
            return Native.lua_istable(Handle, index);
        }

        public TableBuilder CreateTable(int arrayCount, int kvCount)
        {
            return new TableBuilder(this, arrayCount, kvCount);
        }

        public void GetField(int index, string field)
        {
            Native.lua_getfield(Handle, index, field);
        }

        public void SetField(int index, string field)
        {
            Native.lua_setfield(Handle, index, field);
        }
    }
}
