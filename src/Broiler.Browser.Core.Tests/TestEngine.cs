#if BROILER_VM_JS
// The engine the browser has in the -VM configurations, as BrowserApp.NewScriptEngine makes it. In the others ScriptEngine is the
// class of that name, on Broiler.JS.
global using ScriptEngine = Broiler.HtmlBridge.VmScriptEngine;
#endif
