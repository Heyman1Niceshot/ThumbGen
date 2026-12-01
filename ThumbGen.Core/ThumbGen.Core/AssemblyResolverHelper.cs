using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Reflection;
using System.IO;

namespace ThumbGen.Core
{
    public static class AssemblyResolverHelper
    {
        // simple assembly name -> embedded resource name
        private static readonly Dictionary<string, string> s_Embedded = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "NLog", "ThumbGen.Core.Assemblies.NLog.dll" },
            { "Ionic.Zip.Reduced", "ThumbGen.Core.Assemblies.Ionic.Zip.Reduced.dll" },
            { "AvalonDock", "ThumbGen.Core.Assemblies.AvalonDock.dll" },
            { "Fluent", "ThumbGen.Core.Assemblies.Fluent.dll" },
        };

        private static readonly Dictionary<string, Assembly> s_Loaded = new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);

        static AssemblyResolverHelper()
        {

        }

        public static void Init()
        {
            AppDomain.CurrentDomain.AssemblyResolve += Resolver;
        }

        static System.Reflection.Assembly Resolver(object sender, ResolveEventArgs args)
        {
            // Only answer for the exact assemblies we embed. On .NET 4 the runtime also raises
            // AssemblyResolve for satellite assemblies such as "AvalonDock.resources"; the old
            // Contains("Avalon") check answered those with the main AvalonDock dll, which broke
            // WPF's theme lookup and left the whole docking area (Movies + Output Log) blank.
            string _simpleName = new AssemblyName(args.Name).Name;
            string _resource;
            if (string.IsNullOrEmpty(_simpleName) || !s_Embedded.TryGetValue(_simpleName, out _resource))
            {
                return null;
            }

            lock (s_Loaded)
            {
                Assembly _asm;
                if (s_Loaded.TryGetValue(_simpleName, out _asm))
                {
                    return _asm;
                }
                // prefer a copy that is already loaded (e.g. from the exe folder)
                _asm = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => string.Equals(a.GetName().Name, _simpleName, StringComparison.OrdinalIgnoreCase));
                if (_asm == null)
                {
                    _asm = GenericHelpers.GetEmbeddedAssembly(_resource);
                }
                if (_asm != null)
                {
                    s_Loaded[_simpleName] = _asm;
                }
                return _asm;
            }
        }
    }
}
