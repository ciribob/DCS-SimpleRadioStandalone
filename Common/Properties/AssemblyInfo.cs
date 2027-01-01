using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

// General Information about an assembly is controlled through the following
// set of attributes. Change these attribute values to modify the information
// associated with an assembly.

[assembly: AssemblyTitle("SRS-Common")]
[assembly: AssemblyDescription("")]
[assembly: AssemblyConfiguration("")]
[assembly: AssemblyCompany("")]
[assembly: AssemblyProduct("SRS-Common")]
[assembly: AssemblyCopyright("Copyright ©  2016")]
[assembly: AssemblyTrademark("")]
[assembly: AssemblyCulture("")]

// Setting ComVisible to false makes the types in this assembly not visible
// to COM components.  If you need to access a type in this assembly from
// COM, set the ComVisible attribute to true on that type.

[assembly: ComVisible(false)]

// The tests drive the server code directly, without sockets
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("DCS-SR-CommonTests")]

// The following GUID is for the ID of the typelib if this project is exposed to COM

[assembly: Guid("cf8da5c1-0105-4486-9e28-cb2321d8f122")]

// Version information for an assembly consists of the following four values:
//
//      Major Version
//      Minor Version
//      Build Number
//      Revision
//
// You can specify all the values or you can default the Build and Revision Numbers
// by using the '*' as shown below:
// [assembly: AssemblyVersion("1.0.*")]

// Common has GenerateAssemblyInfo=false, so this version stays fixed. The version shown in UI/logs
// (UpdaterChecker.FullVersion) and sent over the wire (UpdaterChecker.ProtocolVersion) are read from
// the entry/host assembly instead, so do not use Common's assembly version for either.
[assembly: AssemblyVersion("1.0.0.5")]
[assembly: AssemblyFileVersion("1.0.0.5")]

[assembly: InternalsVisibleTo("DCS-SR-CommonTests")]