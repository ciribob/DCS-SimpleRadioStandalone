using System;
using System.Runtime.InteropServices;
using System.Text;

namespace SRS.DCS.Lua;

// Thin lua wrapper over the Native API, to handle the .NET/raw conversions.
internal struct State
{
    public IntPtr Handle { get; }

    public static Native.Register CreateRegister(string name, Native.LuaFunction func)
    {
        return new(name, func);
    }

    public State(IntPtr state)
    {
        Handle = state;
    }

    /// <summary>
    /// Pushes a table with the functions, for luaopen_* to return. It's also in the global of that name, as with
    /// luaL_register, unless a script already uses the name for something else.
    /// </summary>
    public void Register(string name, Native.Register[] functions)
    {
        Push(name);
        Native.lua_rawget(Handle, Native.LUA_GLOBALSINDEX);
        var existing = Native.lua_type(Handle, -1);
        if (existing != Native.Types.LUA_TTABLE)
        {
            Native.lua_settop(Handle, -2);
            Native.lua_createtable(Handle, 0, functions.Length);
        }

        foreach (var function in functions)
        {
            Push(function.Name);
            // the delegates are in static fields, so the pointers stay valid
            Native.lua_pushcclosure(Handle, Marshal.GetFunctionPointerForDelegate(function.Function), 0);
            Native.lua_rawset(Handle, -3);
        }

        if (existing == Native.Types.LUA_TNIL)
        {
            Push(name);
            Native.lua_pushvalue(Handle, -2);
            Native.lua_rawset(Handle, Native.LUA_GLOBALSINDEX);
        }
    }

    /// <summary>The argument as text. Numbers count as text, as always in Lua.</summary>
    public bool TryGetString(int arg, out string value)
    {
        value = string.Empty;
        if (Native.lua_type(Handle, arg) is not (Native.Types.LUA_TSTRING or Native.Types.LUA_TNUMBER))
            return false;

        var bytes = Native.lua_tolstring(Handle, arg, out var length);
        value = Marshal.PtrToStringUTF8(bytes, (int)length);
        return true;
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

    /// <summary>Sets a field of the table at the top</summary>
    public void SetField(string field, string value)
    {
        Push(field);
        Push(value);
        Native.lua_rawset(Handle, -3);
    }
}
