using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using _build;
using Quick.Build;
using SharpCompress.Archives;
using YiQiDong.Core;
using YiQiDong.Protocol.V1.Model;

var appFolder = QbFolder.GetAppFolder();
if (appFolder == Environment.CurrentDirectory)
    Environment.CurrentDirectory = Path.GetFullPath("../../../../../");

//准备目录变量
var baseFolder = Environment.CurrentDirectory;

if (!Directory.Exists("bin"))
    Directory.CreateDirectory("bin");

var Id = "tomcat";
var Name = "Tomcat";
var Version = "10.1.50";
var SupportedJavaVersion = "11";


Dictionary<string, string> mirrorDict = new Dictionary<string, string>()
{
    ["https://archive.apache.org/dist/tomcat/"] = "archive.apache.org",
    ["https://mirrors.huaweicloud.com/apache/tomcat/"] = "mirrors.huaweicloud.com"
};

Console.WriteLine($"请选择镜像站：");
var mirror = QbSelect.ArrowSelect(mirrorDict.ToDictionary(t => t.Key, t => t.Value).ToArray(), selectedForegroundColor: ConsoleColor.Green);


var tomcatInfo = new TomcatVersionInfo()
{
    lastestReleasedVersion = Version,
    supportedJavaVersion = SupportedJavaVersion,
    downloadUrl = $"{mirror}tomcat-{Version.Split('.').First()}/v{Version}/bin/apache-tomcat-{Version}.zip"
};

var extractionOptions = new SharpCompress.Common.ExtractionOptions()
{
    ExtractFullPath = true,
    Overwrite = true,
    PreserveFileTime = true
};

var displayDownloadProgress = new Action<QbNet.TransferProgress>(t =>
{
    QbConsole.DisplaySameLineInConsole($"[{t.Current * 100 / t.Total}%]进度：{t.Current.ToString("N0")}/{t.Total.ToString("N0")}，速度：{t.Speed.ToString("N0")}，剩余时间：{t.RemainingTime}");
});

var tmpFolder = Path.Combine("bin", Id);
var tmpFileName = Path.Combine(tmpFolder, Path.GetFileName(tomcatInfo.downloadUrl));
var tmpPublishFolder = Path.Combine(tmpFolder, tomcatInfo.lastestReleasedVersion);

if (Directory.Exists(tmpFolder))
    Directory.Delete(tmpFolder, true);
Directory.CreateDirectory(tmpPublishFolder);

try
{
    if (!File.Exists(tmpFileName))
    {
        Console.WriteLine($"正在从[{tomcatInfo.downloadUrl}]下载...");
        QbNet.DownloadFile(tomcatInfo.downloadUrl, tmpFileName, CancellationToken.None, displayDownloadProgress).Wait();
    }
    Console.WriteLine($"文件[{tmpFileName}]下载完成，正在解压...");
    using (var archive = SharpCompress.Archives.Zip.ZipArchive.Open(tmpFileName))
        archive.WriteToDirectory(tmpPublishFolder, extractionOptions);
    var tmpTomcatFolder = Directory.GetDirectories(tmpPublishFolder).FirstOrDefault();

    Console.WriteLine($"正在打包易启动运行库文件...");

    var Environments = new YiQiDong.Agent.AgentTypes.TextConfigs.EnvironmentVariableInfo[]
    {
        new (){ Key="CATALINA_HOME",Value = "$IMAGE_DIR",Description="程序目录，指向镜像中Tomcat程序目录，一般不要修改，默认为镜像目录。" },
        new (){ Key="CATALINA_BASE",Value = "$CONTAINER_DIR",Description="基础目录，存放conf，webapps的目录，默认为容器目录。" },
        new (){ Key="CATALINA_TMPDIR",Value = "$CONTAINER_DIR/temp",Description="临时目录，存放Tomcat临时文件的目录，默认为容器目录。" },
        new (){ Key="CATALINA_OPTS",Value = "" }
    };
    var ContainerFolders = new Dictionary<string, string>()
    {
        ["$IMAGE_DIR/conf"] = "$CATALINA_BASE/conf",
        ["$IMAGE_DIR/webapps"] = "$CATALINA_BASE/webapps"
    };
    var ConfigFolders = new[] { "$CATALINA_BASE/conf" };

    var textConfigsConfigModel = new YiQiDong.Agent.AgentTypes.TextConfigs.ConfigModel()
    {
        ContainerMetaInfos = new[]
        {
            new YiQiDong.Agent.AgentTypes.TextConfigs.ContainerMetaInfo()
            {
                Platform = new []{ "win"},
                Encoding = "UTF-8",
                StartFileName = "$IMAGE_DIR/bin/catalina.bat",
                StartArguments = "run",
                WorkingDir = "$CONTAINER_DIR",
                Environments = Environments,
                ContainerFolders = ContainerFolders,
                ConfigFolders = ConfigFolders
            },
            new YiQiDong.Agent.AgentTypes.TextConfigs.ContainerMetaInfo()
            {
                Platform = new []{ "linux", "osx"},
                StartFileName = "$IMAGE_DIR/bin/catalina.sh",
                StartArguments = "run",
                WorkingDir = "$CONTAINER_DIR",
                Environments = Environments,
                ContainerFolders = ContainerFolders,
                ConfigFolders = ConfigFolders
            }
        }
    };

    //生成元信息文件                
    var metaObj = new ImageInfo()
    {
        DefaultId = Id,
        Name = Name,
        Version = tomcatInfo.lastestReleasedVersion,
        Tags = new[] { "Web服务器" },
        BuildTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
        Description = "Tomcat 是一个免费的开放源代码的Web 应用服务器。",
        Platform = new[] { "any" },
        Runtime = new[] { $"java-{tomcatInfo.supportedJavaVersion}" },
        AgentType = nameof(YiQiDong.Agent.AgentTypes.TextConfigs),
        AgentConfig = JsonNode.Parse(JsonSerializer.Serialize(textConfigsConfigModel, new JsonSerializerOptions()
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            WriteIndented = true
        })).AsObject()
    };
    var metaFile = Path.Combine(tmpTomcatFolder, Consts.IMAGE_META_FILE);
    File.WriteAllText(metaFile, JsonSerializer.Serialize(metaObj, new JsonSerializerOptions()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    }), Encoding.UTF8);
    //打包
    using (var archive2 = SharpCompress.Archives.Zip.ZipArchive.Create())
    {
        archive2.AddAllFromDirectory(tmpTomcatFolder);
        archive2.SaveTo($"bin/{Id}-{tomcatInfo.lastestReleasedVersion}_{DateTime.Now.ToString("yyyyMMddHHmmss")}.ymg",
            new SharpCompress.Writers.WriterOptions(SharpCompress.Common.CompressionType.LZMA));
    }
}
catch
{
    throw;
}
finally
{
    if (Directory.Exists(tmpFolder))
        Directory.Delete(tmpFolder, true);
}

//打开窗口
QbGui.OpenFolder("bin");
