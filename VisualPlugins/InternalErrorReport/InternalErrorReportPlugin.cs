using System;
using System.Collections.Generic;
using System.Text;

namespace VisualPascalABCPlugins
{
    public class InternalErrorReport_VisualPascalABCPlugin : IVisualPascalABCPlugin
    {
        public static string StringsPrefix = "VPP_IER_";
        IVisualEnvironmentCompiler VisualEnvironmentCompiler;
        private CompilerInternalErrorReport CompilerInternalErrorReport = new CompilerInternalErrorReport();
        private List<string> FileNames = new List<string>();
        private string ReportText=null;
        private string States = "";

        public InternalErrorReport_VisualPascalABCPlugin(IWorkbench Workbench)
        {
        	this.VisualEnvironmentCompiler=Workbench.VisualEnvironmentCompiler;
            VisualEnvironmentCompiler.StandartCompiler.OnChangeCompilerState += new PascalABCCompiler.ChangeCompilerStateEventDelegate(Compiler_OnChangeCompilerState);
            if(VisualEnvironmentCompiler.RemoteCompiler!=null)
                VisualEnvironmentCompiler.RemoteCompiler.OnChangeCompilerState += new PascalABCCompiler.ChangeCompilerStateEventDelegate(Compiler_OnChangeCompilerState);
            if (Workbench.ErrorsListWindow is IExternalCompilerErrorSource external)
                external.ExternalCompilerError += ShowExternalError;
            //CompilerInternalErrorReport.Parent=(VisualEnvironmentCompiler as System.Windows.Forms.Control);
        }
        private void ShowExternalError(ExternalCompilerInternalError error)
        {
            var files = new List<string>();
            if (!string.IsNullOrEmpty(error.FileName))
                files.Add(error.FileName);
            var report = DateTime.Now + Environment.NewLine + ".NET 10" + Environment.NewLine +
                "OS version: " + Environment.OSVersion + Environment.NewLine +
                "Processor count: " + Environment.ProcessorCount + Environment.NewLine +
                error.Details;
            ShowReport(error.Details, report, files);
        }

        private void ShowReport(string message, string report, List<string> files)
        {
            CompilerInternalErrorReport.ErrorMessage.Text = message;
            CompilerInternalErrorReport.ReportText = report;
            CompilerInternalErrorReport.FileNames = files;
            CompilerInternalErrorReport.VEC = VisualEnvironmentCompiler;
            CompilerInternalErrorReport.ShowDialog();
        }

        private string GetInfo()
        {
            string s;
            if (VisualEnvironmentCompiler.Compiler.InternalDebug.DebugVersion)
                s= ", debug version";
            else
                s= ", relase version";
            return string.Format("{0} ({1}){2}{3}", PascalABCCompiler.Compiler.Banner, PascalABCCompiler.Compiler.VersionDateTime.ToShortDateString(),s, Environment.NewLine) +
                    "Runtime version: " + Environment.Version + Environment.NewLine +
                    "OS version: " + Environment.OSVersion + Environment.NewLine+
                    "Processor count: " + Environment.ProcessorCount.ToString() + Environment.NewLine +
                    string.Format("WorkingSet: {0} kb", Environment.WorkingSet / 1024);
                    
        }
        void Compiler_OnChangeCompilerState(PascalABCCompiler.ICompiler sender, PascalABCCompiler.CompilerState State, string FileName)
        {
            States += State.ToString();
            if (FileName != null) 
                States += " "+System.IO.Path.GetFileName(FileName);
            States += Environment.NewLine;
            switch (State)
            {
                case PascalABCCompiler.CompilerState.CompilationStarting:
                    FileNames.Clear();
                    States = "";
                    break;
                case PascalABCCompiler.CompilerState.BeginCompileFile:
                    FileNames.Add(FileName);
                    break;
                case PascalABCCompiler.CompilerState.ReadPCUFile:
                    FileNames.Add(FileName);
                    FileNames.Add(System.IO.Path.ChangeExtension(FileName,".pas"));
                    break;
                case PascalABCCompiler.CompilerState.Ready:
                    foreach (PascalABCCompiler.Errors.Error error in VisualEnvironmentCompiler.Compiler.ErrorsList)
                        if (error is PascalABCCompiler.Errors.CompilerInternalError)
                        {
                            ReportText = DateTime.Now.ToString() + Environment.NewLine;
                            ReportText += GetInfo()+Environment.NewLine;
                            ReportText += "StatesList: " + Environment.NewLine + States + Environment.NewLine;
                            for (int i = 0; i < VisualEnvironmentCompiler.Compiler.ErrorsList.Count; i++)
                                ReportText += string.Format("Error[{0}]: {1}{2}", i, VisualEnvironmentCompiler.Compiler.ErrorsList[i].ToString(),Environment.NewLine);
                            ShowReport(error.ToString(), ReportText, FileNames);
                            return;
                        }
                    break;
            }
        }

        public string Name
        {
            get
            {
                return "InternalError Report Genegator";
            }
        }
        public string Version
        {
            get
            {
                return "1.2";
            }
        }
        public string Copyright
        {
            get
            {
                return "Copyright © 2005-2026 by Ivan Bondarev, Stanislav Mikhalkovich";
            }
        }


        public void GetGUI(List<IPluginGUIItem> MenuItems, List<IPluginGUIItem> ToolBarItems)
        {
        }

    }
}
