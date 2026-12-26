/*
    Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
    Apache License Version 2.0
*/
using System;
using System.Reflection;

// This file is only compiled when building with the .NET SDK (dotnet build), which does not
// support COMReference items. It provides the small subset of the "Scripting" (Scripting.FileSystemObject)
// interop assembly used by FastSizeGenerator, using late binding so runtime behavior stays the same.
// When building with full MSBuild (Visual Studio) the COM reference is used instead and this file is skipped.
namespace Scripting
{
    public sealed class FileSystemObjectClass
    {
        private readonly object _fso;

        public FileSystemObjectClass()
        {
            var type = Type.GetTypeFromProgID("Scripting.FileSystemObject");
            if (type == null)
                throw new InvalidOperationException("Scripting.FileSystemObject is not registered on this system.");
            _fso = Activator.CreateInstance(type);
        }

        public dynamic GetFolder(string path)
        {
            return _fso.GetType().InvokeMember("GetFolder", BindingFlags.InvokeMethod, null, _fso,
                new object[] { path });
        }
    }
}
