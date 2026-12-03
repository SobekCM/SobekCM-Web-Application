using EngineAgnosticLayerDbAccess;
using SobekCM.Core.MicroservicesClient;
using System;
using System.IO;
using System.Xml;

namespace SobekCM.Builder_Library.Settings
{
    /// <summary> Reads the builder configuration file, which is configured differently than the standard configuration file </summary>
    public static class MultiInstance_Builder_Settings_Reader
    {
        /// <summary> Read all the information about the instance(s) for the builder to operate over </summary>
        /// <param name="ConfigFile"> Filename and path of the configuration </param>
        /// <returns> TRUE if successful, otherwise FALSE </returns>
        public static bool Read_Config(string ConfigFile)
        {
            try
            {
                // Clear any previously loaded data
                MultiInstance_Builder_Settings.Clear();

                // If the file does not exist log an error return FALSE
                if (!File.Exists(ConfigFile))
                {
                    MultiInstance_Builder_Settings.Add_Error("ERROR! Configuration file is missing!");
                    MultiInstance_Builder_Settings.Add_Error("Looked for '" + ConfigFile + "' but was missing");
                    return false;
                }

                // Open a stream to the configuration file
                var reader = new StreamReader(ConfigFile);
                var xmlReader = new XmlTextReader(reader);
                while (xmlReader.Read())
                {
                    if (xmlReader.NodeType == XmlNodeType.Element)
                    {
                        string node_name = xmlReader.Name.ToLower();
                        switch (node_name)
                        {
                            case "instances":
                                read_instances(xmlReader.ReadSubtree());
                                break;

                            case "ghostscript_executable":
                                xmlReader.Read();
                                MultiInstance_Builder_Settings.Ghostscript_Executable = xmlReader.Value;
                                break;

                            case "imagemagick_executable":
                                xmlReader.Read();
                                MultiInstance_Builder_Settings.ImageMagick_Executable = xmlReader.Value;
                                break;

                            case "tesseract_executable":
                                xmlReader.Read();
                                MultiInstance_Builder_Settings.Tesseract_Executable = Resolve_Executable(xmlReader.Value, "tesseract.exe", "tesseract");
                                break;

                            case "openjpeg_executable":
                                // OpenJPEG's encoder, for JPEG2000s while Kakadu isn't installed beside the Builder
                                xmlReader.Read();
                                SobekCM.Resource_Object.Utilities.Image_Derivative_Creation_Processor.OpenJpeg_Executable = Resolve_Executable(xmlReader.Value, "opj_compress.exe", "opj_compress");
                                break;

                            case "libreoffice_executable":
                                xmlReader.Read();
                                MultiInstance_Builder_Settings.LibreOffice_Executable = Resolve_Executable(xmlReader.Value, "soffice.com", "soffice");
                                break;

                            case "pause_between_polls":
                                xmlReader.Read();
                                int testValue;
                                if (Int32.TryParse(xmlReader.Value, out testValue))
                                    MultiInstance_Builder_Settings.Override_Seconds_Between_Polls = testValue;
                                break;

                            case "stop_hour":
                                xmlReader.Read();
                                int stopHourValue;
                                if (Int32.TryParse(xmlReader.Value, out stopHourValue))
                                    MultiInstance_Builder_Settings.Stop_Hour = stopHourValue;
                                break;

                            case "timezone":
                                xmlReader.Read();
                                MultiInstance_Builder_Settings.TimeZone = xmlReader.Value;
                                break;

                            case "write_trace_log_to_resource_folder":
                                xmlReader.Read();
                                bool traceToResourceFolder;
                                if (Boolean.TryParse(xmlReader.Value, out traceToResourceFolder))
                                    MultiInstance_Builder_Settings.Write_Trace_Log_To_Resource_Folder = traceToResourceFolder;
                                break;

                            case "connections":
                                // This is the old ( pre version 4.10.0 ) format of instance information
                                // This will remain backwardly compatible for a while
                                read_legacy_instance_config(xmlReader.ReadSubtree());
                                break;

                        }
                    }
                }

                xmlReader.Close();
                reader.Close();

                // Recompute the next actual stop date/time from Stop_Hour (and TimeZone, if configured) - do
                // this after the full file is parsed, rather than in the "stop_hour" case above, since that
                // element may appear before "timezone" in the file and Recalculate_Next_Stop_Time() needs
                // both settled first
                MultiInstance_Builder_Settings.Recalculate_Next_Stop_Time();

                // Ensure some instances were found
                if (MultiInstance_Builder_Settings.Instances.Count == 0)
                {
                    MultiInstance_Builder_Settings.Add_Error("WARNING: Configuration file read successfully, but no instance configurations were found in the file.");
                    return false;
                }

                return true;
            }
            catch (Exception ee)
            {
                MultiInstance_Builder_Settings.Add_Error("EXCEPTION! Unexpected exception caught while trying to read the buidler configuration file");
                MultiInstance_Builder_Settings.Add_Error(ee.Message);
                return false;
            }
        }

        /// <summary> Resolves a configured external-tool executable setting </summary>
        /// <remarks> If the configured value doesn't point at an existing file (e.g. someone pointed this
        /// at the tool's install folder rather than a specific executable), the expected executable name
        /// for the current OS is appended for them. </remarks>
        private static string Resolve_Executable(string ConfiguredValue, string WindowsExecutableName, string OtherExecutableName)
        {
            if (String.IsNullOrWhiteSpace(ConfiguredValue))
                return ConfiguredValue;

            string value = ConfiguredValue.Trim();
            if (File.Exists(value))
                return value;

            string expectedName = OperatingSystem.IsWindows() ? WindowsExecutableName : OtherExecutableName;
            return Path.Combine(value, expectedName);
        }

        private static void read_legacy_instance_config(XmlReader ReaderXml)
        {
            while (ReaderXml.Read())
            {
                // Only detect start elements.
                if (ReaderXml.NodeType == XmlNodeType.Element)
                {
                    // Get element name and switch on it.
                    switch (ReaderXml.Name.ToLower())
                    {
                        case "connection_string":
                            var singleInstance = new Single_Instance_Configuration();
                            if (ReaderXml.MoveToAttribute("active"))
                            {
                                if (ReaderXml.Value.ToLower() == "false")
                                    singleInstance.Is_Active = false;
                            }
                            if (ReaderXml.MoveToAttribute("name"))
                                singleInstance.Name = ReaderXml.Value.Trim();
                            if (ReaderXml.MoveToAttribute("type"))
                            {
                                if (ReaderXml.Value.ToLower() == "postgresql")
                                    singleInstance.DatabaseConnection.Database_Type = EalDbTypeEnum.PostgreSQL;
                            }
                            ReaderXml.Read();
                            singleInstance.DatabaseConnection.Connection_String = ReaderXml.Value;

                            // Add the default microservice endpoints then
                            singleInstance.Microservices.Add_Endpoint("Builder.Get_Builder_Settings", "[BASEURL]/engine/builder/settings/protobuf?IncludeDescs={0}", Microservice_Endpoint_Protocol_Enum.PROTOBUF);
                            singleInstance.Microservices.Add_Endpoint("Configuration.Extensions", "[BASEURL]/engine/config/extensions/protobuf", Microservice_Endpoint_Protocol_Enum.PROTOBUF);
                            singleInstance.Microservices.Add_Endpoint("Configuration.Metadata", "[BASEURL]/engine/config/metadata/protobuf", Microservice_Endpoint_Protocol_Enum.PROTOBUF);
                            singleInstance.Microservices.Add_Endpoint("Configuration.OAI_PMH", "[BASEURL]/engine/config/oaipmh/protobuf", Microservice_Endpoint_Protocol_Enum.PROTOBUF);

                            // Esnure it has SOME name
                            if (String.IsNullOrWhiteSpace(singleInstance.Name))
                                singleInstance.Name = "Connection" + (MultiInstance_Builder_Settings.Instances.Count + 1);

                            // Add this to the list of instances
                            MultiInstance_Builder_Settings.Instances.Add(singleInstance);
                            break;
                    }
                }
            }
        }

        private static void read_instances(XmlReader ReaderXml)
        {
            var singleInstance = new Single_Instance_Configuration();

            while (ReaderXml.Read())
            {
                // Only detect start elements.
                if (ReaderXml.NodeType == XmlNodeType.Element)
                {
                    // Get element name and switch on it.
                    switch (ReaderXml.Name.ToLower())
                    {
                        case "instance":
                            singleInstance = new Single_Instance_Configuration();
                            if (ReaderXml.MoveToAttribute("active"))
                            {
                                if (ReaderXml.Value.ToLower() == "false")
                                    singleInstance.Is_Active = false;
                            }
                            if (ReaderXml.MoveToAttribute("name"))
                                singleInstance.Name = ReaderXml.Value.Trim();
                            break;

                        case "connection_string":
                            if (ReaderXml.MoveToAttribute("type"))
                            {
                                if (ReaderXml.Value.ToLower() == "postgresql")
                                    singleInstance.DatabaseConnection.Database_Type = EalDbTypeEnum.PostgreSQL;
                            }
                            ReaderXml.Read();
                            singleInstance.DatabaseConnection.Connection_String = ReaderXml.Value;
                            break;

                        case "microservices":
                            MicroservicesClient_Config_Reader.Read_Microservices_Client_Details(ReaderXml.ReadSubtree(), singleInstance.Microservices, String.Empty);
                            break;

                        case "gcs_service_account_json_path":
                            ReaderXml.Read();
                            singleInstance.Gcs_Service_Account_Json_Path = ReaderXml.Value;
                            break;
                    }
                }
                else if ((ReaderXml.NodeType == XmlNodeType.EndElement) && (ReaderXml.Name.ToLower() == "instance"))
                {
                    // Esnure it has SOME name
                    if (String.IsNullOrWhiteSpace(singleInstance.Name))
                        singleInstance.Name = "Connection" + (MultiInstance_Builder_Settings.Instances.Count + 1);

                    // Add this to the list of instances
                    MultiInstance_Builder_Settings.Instances.Add(singleInstance);
                }
            }
        }
    }
}
