using DevExpress.AspNetCore.Reporting.ParametersPanel;
using DevExpress.AspNetCore.Reporting.QueryBuilder;
using DevExpress.AspNetCore.Reporting.ReportDesigner;
using DevExpress.AspNetCore.Reporting.WebDocumentViewer;

namespace DevExpress.AspNetCore;

public static class BuilderFactoryExtensions
{
	public static ReportDesignerBuilder ReportDesigner(this BuilderFactory factory)
	{
		return new ReportDesignerBuilder(factory.HtmlHelper);
	}

	public static ReportDesignerBuilder ReportDesigner(this BuilderFactory factory, string name)
	{
		return new ReportDesignerBuilder(factory.HtmlHelper, name);
	}

	public static WebDocumentViewerBuilder WebDocumentViewer(this BuilderFactory factory)
	{
		return new WebDocumentViewerBuilder(factory.HtmlHelper);
	}

	public static WebDocumentViewerBuilder WebDocumentViewer(this BuilderFactory factory, string name)
	{
		return new WebDocumentViewerBuilder(factory.HtmlHelper, name);
	}

	public static ReportParametersPanelBuilder ReportParametersPanel(this BuilderFactory factory)
	{
		return new ReportParametersPanelBuilder(factory.HtmlHelper);
	}

	public static ReportParametersPanelBuilder ReportParametersPanel(this BuilderFactory factory, string name)
	{
		return new ReportParametersPanelBuilder(factory.HtmlHelper, name);
	}

	public static QueryBuilderHtmlContentBuilder QueryBuilder(this BuilderFactory factory)
	{
		return new QueryBuilderHtmlContentBuilder(factory.HtmlHelper);
	}

	public static QueryBuilderHtmlContentBuilder QueryBuilder(this BuilderFactory factory, string name)
	{
		return new QueryBuilderHtmlContentBuilder(factory.HtmlHelper, name);
	}
}
using System.Linq;
using DevExpress.Data.Entity;
using DevExpress.XtraReports.Web.ReportDesigner.Native.Services;
using Microsoft.Extensions.Configuration;

namespace DevExpress.AspNetCore.DataAccess.Internal;

public class ConfigurationConnectionStringProvider : IConfigConnectionStringProvider, IConnectionStringsProvider
{
	private readonly IConfigurationSection configurationSection;

	public ConfigurationConnectionStringProvider(IConfigurationSection configurationSection)
	{
		this.configurationSection = configurationSection;
	}

	public IConnectionStringInfo[] GetConnections()
	{
		return new IConnectionStringInfo[0];
	}

	public IConnectionStringInfo[] GetConfigFileConnections()
	{
		if (configurationSection != null)
		{
			return (from cs in configurationSection.GetChildren()
				where !string.IsNullOrEmpty(cs.Value) && !string.IsNullOrEmpty(cs.Key)
				select CreateConnectionStringInfo(cs.Key, cs.Value)).ToArray();
		}
		return GetConnections();
	}

	protected virtual IConnectionStringInfo CreateConnectionStringInfo(string name, string connectionString)
	{
		return new ConnectionStringInfo
		{
			Name = name,
			RunTimeConnectionString = connectionString
		};
	}

	public virtual IConnectionStringInfo GetConnectionStringInfo(string connectionStringName)
	{
		string text = configurationSection?[connectionStringName];
		if (text != null)
		{
			return CreateConnectionStringInfo(connectionStringName, text);
		}
		return null;
	}

	public string GetConnectionString(string connectionStringName)
	{
		return GetConnectionStringInfo(connectionStringName)?.RunTimeConnectionString;
	}
}
using System;
using DevExpress.AspNetCore.Reporting.Native;
using DevExpress.XtraReports.Web.ClientControls;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace DevExpress.AspNetCore.Reporting;

public abstract class ClientControlContentBuilderBase<TSettings, TImpl> : HtmlContentBuilderBase<TSettings, TImpl> where TSettings : ClientControlSettingsBase, new() where TImpl : ClientControlContentBuilderBase<TSettings, TImpl>
{
	public TImpl Name(string name)
	{
		Settings.Name = name;
		return (TImpl)this;
	}

	public TImpl Nonce(string nonce)
	{
		Settings.Nonce = nonce;
		return (TImpl)this;
	}

	public TImpl Width(string width)
	{
		Settings.Width = width;
		return (TImpl)this;
	}

	public TImpl Height(string height)
	{
		Settings.Height = height;
		return (TImpl)this;
	}

	public TImpl AutoBind(bool autoBind)
	{
		Settings.AutoBind = autoBind;
		return (TImpl)this;
	}

	public TImpl CssClassName(string cssClassName)
	{
		Settings.CssClassName = cssClassName;
		return (TImpl)this;
	}

	public TImpl RightToLeft(bool rightToLeft)
	{
		Settings.RightToLeft = rightToLeft;
		return (TImpl)this;
	}

	public TImpl ClientSideModelSettings(Action<ClientSideModelSettings> configure)
	{
		configure(Settings.ClientSideModelSettings);
		return (TImpl)this;
	}

	public ClientControlContentBuilderBase(IHtmlHelper htmlHelper)
		: base(htmlHelper)
	{
	}
}
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using DevExpress.AspNetCore.Reporting.Logging;
using DevExpress.XtraReports.Web.ClientControls;
using DevExpress.XtraReports.Web.Native.ClientControls.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DevExpress.AspNetCore.Reporting;

internal class Logger : ILoggerService
{
	private struct StructuredMessage
	{
		public string MessageTemplate { get; set; }

		public string[] MessageValues { get; set; }

		public string RawMessage { get; set; }
	}

	private readonly string RequestId = Guid.NewGuid().ToString("N");

	private readonly int PID = Process.GetCurrentProcess().Id;

	private readonly int ThreadId = Thread.CurrentThread.ManagedThreadId;

	private readonly ILogger<Logger> logger;

	private readonly LoggerOptions loggerOptions;

	private LoggerService StaticLogger => LoggerService.InternalInstance;

	public Logger(ILogger<Logger> logger, IOptions<LoggerOptions> loggerOptions)
	{
		this.logger = logger;
		this.loggerOptions = loggerOptions.Value;
	}

	public void LogCritical(Exception exception, string message)
	{
		StructuredMessage structuredMessage = FormatMessage(message);
		ILogger<Logger> logger = this.logger;
		string messageTemplate = structuredMessage.MessageTemplate;
		object[] messageValues = structuredMessage.MessageValues;
		logger.LogCritical(exception, messageTemplate, messageValues);
		StaticLogger.Critical(exception, structuredMessage.RawMessage);
	}

	public void LogDebug(string message)
	{
		StructuredMessage structuredMessage = FormatMessage(message);
		LogDebugRaw(structuredMessage);
	}

	public void LogDebug(Func<string> getMessage)
	{
		if (logger.IsEnabled(LogLevel.Debug))
		{
			StructuredMessage structuredMessage = FormatMessage(getMessage());
			LogDebugRaw(structuredMessage);
		}
	}

	private void LogDebugRaw(StructuredMessage structuredMessage)
	{
		ILogger<Logger> logger = this.logger;
		string messageTemplate = structuredMessage.MessageTemplate;
		object[] messageValues = structuredMessage.MessageValues;
		logger.LogDebug(messageTemplate, messageValues);
	}

	public void LogError(Exception exception, string message)
	{
		StructuredMessage structuredMessage = FormatMessage(message);
		ILogger<Logger> logger = this.logger;
		string messageTemplate = structuredMessage.MessageTemplate;
		object[] messageValues = structuredMessage.MessageValues;
		logger.LogError(exception, messageTemplate, messageValues);
		StaticLogger.Error(exception, structuredMessage.RawMessage);
	}

	public void LogInfo(string message)
	{
		StructuredMessage structuredMessage = FormatMessage(message);
		ILogger<Logger> logger = this.logger;
		string messageTemplate = structuredMessage.MessageTemplate;
		object[] messageValues = structuredMessage.MessageValues;
		logger.LogInformation(messageTemplate, messageValues);
		StaticLogger.Info(structuredMessage.RawMessage);
	}

	public void LogTrace(Func<string> getMessage)
	{
		if (logger.IsEnabled(LogLevel.Trace))
		{
			StructuredMessage structuredMessage = FormatMessage(getMessage());
			LogTraceRaw(structuredMessage);
		}
	}

	public void LogTrace(string message)
	{
		StructuredMessage structuredMessage = FormatMessage(message);
		LogTraceRaw(structuredMessage);
	}

	private void LogTraceRaw(StructuredMessage structuredMessage)
	{
		ILogger<Logger> logger = this.logger;
		string messageTemplate = structuredMessage.MessageTemplate;
		object[] messageValues = structuredMessage.MessageValues;
		logger.LogTrace(messageTemplate, messageValues);
	}

	public void LogWarning(string message)
	{
		StructuredMessage structuredMessage = FormatMessage(message);
		ILogger<Logger> logger = this.logger;
		string messageTemplate = structuredMessage.MessageTemplate;
		object[] messageValues = structuredMessage.MessageValues;
		logger.LogWarning(messageTemplate, messageValues);
		StaticLogger.Warning(structuredMessage.RawMessage);
	}

	private StructuredMessage FormatMessage(string message)
	{
		string text = "";
		string text2 = "";
		IDictionary<string, string> messageDetails = GetMessageDetails();
		if (!string.IsNullOrEmpty(loggerOptions.Prefix))
		{
			text += loggerOptions.Prefix;
			text2 += loggerOptions.Prefix;
		}
		string text3 = WrapCurlyBraces(message);
		text += text3;
		text2 += text3;
		string text4 = string.Join(" ", messageDetails.Keys.Select((string x) => $"{x}: {{{x}}}."));
		text = string.Join(Environment.NewLine, text, text4);
		string text5 = string.Join(" ", messageDetails.Select((KeyValuePair<string, string> x) => x.Key + ": " + x.Value + "."));
		text2 = string.Join(Environment.NewLine, text2, text5);
		if (!string.IsNullOrEmpty(loggerOptions.Suffix))
		{
			text += loggerOptions.Suffix;
			text2 += loggerOptions.Suffix;
		}
		return new StructuredMessage
		{
			RawMessage = text2,
			MessageTemplate = text,
			MessageValues = messageDetails.Values.ToArray()
		};
	}

	private string WrapCurlyBraces(string rawMessage)
	{
		return rawMessage.Replace("{", "{{").Replace("}", "}}");
	}

	private IDictionary<string, string> GetMessageDetails()
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>();
		if (loggerOptions.LogTimeStamp)
		{
			dictionary.Add("Timestamp", DateTime.Now.ToString("O"));
		}
		if (loggerOptions.LogMachineName)
		{
			dictionary.Add("MachineName", Environment.MachineName);
		}
		if (loggerOptions.LogProcessId)
		{
			dictionary.Add("PID", $"{PID}");
		}
		if (loggerOptions.LogThreadId)
		{
			dictionary.Add("ThreadId", $"{ThreadId}");
		}
		if (loggerOptions.LogRequestId)
		{
			dictionary.Add("RequestId", RequestId ?? "");
		}
		return dictionary;
	using System.ComponentModel;
using DevExpress.DataAccess.Web;
using DevExpress.Licensing;
using DevExpress.XtraReports.Web.Native.ClientControls.Services.NetCore;
using Microsoft.Extensions.DependencyInjection;

namespace DevExpress.AspNetCore.Reporting;

[DXLicenseASP]
public class QueryBuilderConfigurationBuilder
{
	private readonly IServiceCollection serviceCollection;

	public QueryBuilderConfigurationBuilder(IServiceCollection serviceCollection)
	{
		this.serviceCollection = serviceCollection;
	}

	[EditorBrowsable(EditorBrowsableState.Never)]
	public QueryBuilderConfigurationBuilder RegisterDataSourceWizardDBSchemaProviderFactory<T>() where T : IDataSourceWizardDBSchemaProviderFactory
	{
		ReportingConfiguratorBase.RegisterTransient<IDataSourceWizardDBSchemaProviderFactory, T>(serviceCollection);
		return this;
	}

	public QueryBuilderConfigurationBuilder RegisterDataSourceWizardDBSchemaProviderExFactory<T>() where T : IDataSourceWizardDBSchemaProviderExFactory
	{
		ReportingConfiguratorBase.RegisterTransient<IDataSourceWizardDBSchemaProviderExFactory, T>(serviceCollection);
		return this;
	}
}

}
using DevExpress.AspNetCore.DataAccess.Internal;
using DevExpress.AspNetCore.Reporting.ReportDesigner.Native.Services;
using DevExpress.DataAccess.Native.Web;
using DevExpress.DataAccess.Web;
using DevExpress.XtraReports.Web.Native.ClientControls.Services.NetCore;
using DevExpress.XtraReports.Web.ReportDesigner.Native.Services;
using DevExpress.XtraReports.Web.WebDocumentViewer.Native.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace DevExpress.AspNetCore.Reporting;

public class ReportDesignerConfigurationBuilder
{
	private readonly IServiceCollection serviceCollection;

	public ReportDesignerConfigurationBuilder(IServiceCollection serviceCollection)
	{
		this.serviceCollection = serviceCollection;
	}

	public ReportDesignerConfigurationBuilder RegisterDataSourceWizardConfigFileConnectionStringsProvider()
	{
		RegisterDataSourceWizardConnectionStringsProvider<ConfigFileDataSourceWizardConnectionStringsProvider>();
		return this;
	}

	public ReportDesignerConfigurationBuilder RegisterDataSourceWizardConfigFileJsonConnectionStringsProvider()
	{
		RegisterDataSourceWizardJsonConnectionStorage<DataSourceWizardJsonConnectionStorageService>();
		ReportingConfiguratorBase.RegisterSingleton<IConfigJsonDataSourceConnectionStringProvider, GlobalConfigJsonDataSourceConnectionStringProvider>(serviceCollection);
		return this;
	}

	public ReportDesignerConfigurationBuilder RegisterDataSourceWizardMongoDBConnectionStringsProvider<T>() where T : class, IDataSourceWizardMongoDBConnectionStringsProvider
	{
		ReportingConfiguratorBase.RegisterTransient<IDataSourceWizardMongoDBConnectionStringsProvider, T>(serviceCollection);
		return this;
	}

	public ReportDesignerConfigurationBuilder RegisterDataSourceWizardConfigFileMongoDBConnectionStringsProvider()
	{
		RegisterDataSourceWizardMongoDBConnectionStringsProvider<DataSourceWizardMongoDBConnectionStringsProvider>();
		return this;
	}

	public ReportDesignerConfigurationBuilder RegisterDataSourceWizardConfigurationConnectionStringsProvider(IConfigurationSection connectionStringsSection)
	{
		ReportingConfiguratorBase.RegisterSingleton(serviceCollection, (IConfigConnectionStringProvider)new ConfigurationConnectionStringProvider(connectionStringsSection));
		RegisterDataSourceWizardConnectionStringsProvider<ConfigFileDataSourceWizardConnectionStringsProvider>();
		return this;
	}

	public ReportDesignerConfigurationBuilder RegisterDataSourceWizardConfigurationConnectionStringsProvider(IConfigurationSection connectionStringsSection, IConfigurationSection jsonDataSourceConnectionStringsSection)
	{
		ReportingConfiguratorBase.RegisterSingleton(serviceCollection, (IConfigConnectionStringProvider)new ConfigurationConnectionStringProvider(connectionStringsSection));
		RegisterDataSourceWizardConnectionStringsProvider<ConfigFileDataSourceWizardConnectionStringsProvider>();
		ReportingConfiguratorBase.RegisterSingleton(serviceCollection, (IConfigJsonDataSourceConnectionStringProvider)new ConfigSectionJsonDataSourceConnectionStringProvider(jsonDataSourceConnectionStringsSection));
		RegisterDataSourceWizardJsonConnectionStorage<DataSourceWizardJsonConnectionStorageService>();
		return this;
	}

	public ReportDesignerConfigurationBuilder RegisterDataSourceWizardConnectionStringsProvider<T>(bool overrideWebConfigConnections) where T : class, IDataSourceWizardConnectionStringsProvider, new()
	{
		if (overrideWebConfigConnections)
		{
			RegisterDataSourceWizardConnectionStringsProvider<DataSourceWizardEmptyConnectionStringsProvider<T>>();
			ReportingConfiguratorBase.RegisterTransient<IConnectionProviderFactory, WizardConnectionsBasedConnectionProviderFactory<T>>(serviceCollection);
		}
		else
		{
			RegisterDataSourceWizardConnectionStringsProvider<T>();
		}
		return this;
	}

	public ReportDesignerConfigurationBuilder RegisterDataSourceWizardDBSchemaProviderExFactory<T>(bool overrideReportPreviewProvider) where T : class, IDataSourceWizardDBSchemaProviderExFactory
	{
		new QueryBuilderConfigurationBuilder(serviceCollection).RegisterDataSourceWizardDBSchemaProviderExFactory<T>();
		if (overrideReportPreviewProvider)
		{
			new WebDocumentViewerConfigurationBuilder(serviceCollection).RegisterDBSchemaProviderExFactory<DBSchemaProviderExFactoryWrapper>();
		}
		return this;
	}

	public ReportDesignerConfigurationBuilder RegisterDataSourceWizardConnectionStringsProvider<T>() where T : class, IDataSourceWizardConnectionStringsProvider
	{
		ReportingConfiguratorBase.RegisterTransient<IDataSourceWizardConnectionStringsProvider, T>(serviceCollection);
		return this;
	}

	public ReportDesignerConfigurationBuilder RegisterDataSourceWizardJsonConnectionStorage<T>(bool overrideWebConfigConnections) where T : class, IDataSourceWizardJsonConnectionStorage
	{
		RegisterDataSourceWizardJsonConnectionStorage<T>();
		if (overrideWebConfigConnections)
		{
			new WebDocumentViewerConfigurationBuilder(serviceCollection).RegisterJsonDataConnectionProviderFactory<JsonDataConnectionProviderFactoryWrapper>();
		}
		return this;
	}

	public ReportDesignerConfigurationBuilder RegisterObjectDataSourceWizardTypeProvider<T>() where T : class, IObjectDataSourceWizardTypeProvider
	{
		ReportingConfiguratorBase.RegisterTransient<IObjectDataSourceWizardTypeProvider, T>(serviceCollection);
		return this;
	}

	public ReportDesignerConfigurationBuilder RegisterObjectDataSourceConstructorFilterService<T>() where T : class, IObjectDataSourceConstructorFilterService
	{
		ReportingConfiguratorBase.RegisterTransient<IObjectDataSourceConstructorFilterService, T>(serviceCollection);
		return this;
	}

	public ReportDesignerConfigurationBuilder RegisterObjectDataSourceMemberFilterService<T>() where T : class, IObjectDataSourceMemberFilterService
	{
		ReportingConfiguratorBase.RegisterTransient<IObjectDataSourceMemberFilterService, T>(serviceCollection);
		return this;
	}

	public ReportDesignerConfigurationBuilder RegisterDataSourceWizardJsonConnectionStorage<T>() where T : class, IDataSourceWizardJsonConnectionStorage
	{
		ReportingConfiguratorBase.RegisterTransient<IDataSourceWizardJsonConnectionStorage, T>(serviceCollection);
		return this;
	}

	public ReportDesignerConfigurationBuilder EnableCustomSql()
	{
		RegisterSqlDataSourceWizardCustomizationService<DataSourceWizardEnableCustomQueryService>();
		return this;
	}

	public ReportDesignerConfigurationBuilder RegisterSqlDataSourceWizardCustomizationService<T>() where T : ISqlDataSourceWizardCustomizationService
	{
		ReportingConfiguratorBase.RegisterTransient<ISqlDataSourceWizardCustomizationService, T>(serviceCollection);
		return this;
	}
}
using System;
using System.Linq;
using DevExpress.AspNetCore.Reporting.Native.Services;
using DevExpress.XtraReports.Web.Extensions.Services;
using DevExpress.XtraReports.Web.Native.ClientControls.Services.NetCore;
using DevExpress.XtraReports.Web.WebDocumentViewer.Native.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace DevExpress.AspNetCore.Reporting;

public class ReportingConfigurationBuilder : ReportingConfigurationBuilderBase<ReportingConfigurationBuilder>
{
	public ReportingConfigurationBuilder(IServiceCollection serviceCollection)
		: base(serviceCollection)
	{
	}

	public ReportingConfigurationBuilder DisableCheckForCustomControllers()
	{
		ServiceDescriptor serviceDescriptor = serviceCollection.FirstOrDefault((ServiceDescriptor x) => x.ServiceType == typeof(IConfigureOptions<MvcOptions>) && x.ImplementationType == typeof(MvcOptionsVerifyReportingControllers));
		if (serviceDescriptor != null)
		{
			serviceCollection.Remove(serviceDescriptor);
		}
		return this;
	}

	public ReportingConfigurationBuilder UseAsyncEngine()
	{
		RegisterSingleton(new AsyncModeSettings(useReportResolverAsync: true));
		return this;
	}

	public ReportingConfigurationBuilder ConfigureWebDocumentViewer(Action<WebDocumentViewerConfigurationBuilder> configure)
	{
		WebDocumentViewerConfigurationBuilder obj = new WebDocumentViewerConfigurationBuilder(serviceCollection);
		configure(obj);
		return this;
	}

	public ReportingConfigurationBuilder ConfigureReportDesigner(Action<ReportDesignerConfigurationBuilder> configure)
	{
		ReportDesignerConfigurationBuilder obj = new ReportDesignerConfigurationBuilder(serviceCollection);
		configure(obj);
		return this;
	}

	public ReportingConfigurationBuilder ConfigureQueryBuilder(Action<QueryBuilderConfigurationBuilder> configure)
	{
		QueryBuilderConfigurationBuilder obj = new QueryBuilderConfigurationBuilder(serviceCollection);
		configure(obj);
		return this;
	}

	private void RegisterSingleton<T>(T instance)
	{
		ReportingConfiguratorBase.RegisterSingleton(serviceCollection, instance);
	}
}
using System;

namespace DevExpress.AspNetCore.Reporting;

public class ReportingConfigurationException : Exception
{
	public ReportingConfigurationException(string message)
		: base(message)
	{
	}
}
using DevExpress.XtraReports.Configuration;

namespace DevExpress.AspNetCore.Reporting;

public class ReportingSettings
{
	public UserDesignerOptions UserDesignerOptions => Settings.Default.UserDesignerOptions;

	public DesignAnalyzerOptions DesignAnalyzerOptions => Settings.Default.DesignAnalyzerOptions;
}
using System;
using System.ComponentModel;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace DevExpress.AspNetCore.Reporting;

[EditorBrowsable(EditorBrowsableState.Never)]
public static class StartupExtensions
{
	[Obsolete("This method is no longer used. Review the following document for more information: https://go.devexpress.com/Reporting_BC1019255.aspx", true)]
	public static IMvcBuilder AddDefaultReportingControllers(this IMvcBuilder builder)
	{
		return builder;
	}

	[Obsolete("This method is no longer used. Review the following document for more information: https://go.devexpress.com/Reporting_BC1019255.aspx")]
	public static IMvcBuilder RemoveDefaultReportingControllers(this IMvcBuilder builder)
	{
		return builder;
	}

	public static IServiceCollection ConfigureReportingServices(this IServiceCollection services, Action<ReportingConfigurationBuilder> configure)
	{
		configure(new ReportingConfigurationBuilder(services));
		return services;
	}

	public static IApplicationBuilder UseReporting(this IApplicationBuilder builder, Action<ReportingSettings> configure)
	{
		configure(new ReportingSettings());
		return builder;
	}
}
using System;
using System.IO;
using DevExpress.AspNetCore.Reporting.WebDocumentViewer.Native.Services;
using DevExpress.DataAccess.Web;
using DevExpress.XtraReports.Web.Native.ClientControls.Services.NetCore;
using DevExpress.XtraReports.Web.WebDocumentViewer;
using DevExpress.XtraReports.Web.WebDocumentViewer.Native;
using DevExpress.XtraReports.Web.WebDocumentViewer.Native.Services;
using Microsoft.Extensions.DependencyInjection;

namespace DevExpress.AspNetCore.Reporting;

public class WebDocumentViewerConfigurationBuilder
{
	private const string UnsupportedStorageSynchronizationModeException = "Unsupported StorageSynchronizationMode value.";

	internal IServiceCollection ServiceCollection { get; }

	public WebDocumentViewerConfigurationBuilder(IServiceCollection serviceCollection)
	{
		ServiceCollection = serviceCollection;
	}

	public WebDocumentViewerConfigurationBuilder UseCachedReportSourceBuilder()
	{
		RegisterSingleton<ICachedReportSourceWebWrapper, CachedReportSourceWebWrapper>();
		return this;
	}

	public WebDocumentViewerConfigurationBuilder DisableCachedDocumentSource()
	{
		RegisterScoped<IDocumentManagementServiceAsync, DocumentManagementServiceAsync>();
		RegisterScoped<IDocumentManagementService, DocumentManagementService>();
		RegisterScoped<IDocumentStorageAsync, DocumentStorageLegacyAsync>();
		RegisterScoped<IDocumentStorage, DocumentStorageLegacy>();
		RegisterSingleton<DocumentCacheLegacy, DocumentCacheLegacy>();
		return this;
	}

	public WebDocumentViewerConfigurationBuilder UseFileDocumentStorage(string workingDirectory)
	{
		UseFileDocumentStorage(workingDirectory, StorageSynchronizationMode.InterThread);
		return this;
	}

	public WebDocumentViewerConfigurationBuilder UseDbStorage(string connectionString)
	{
		XpoStorageOptions instance = new XpoStorageOptions(connectionString);
		RegisterSingleton(instance);
		RegisterSingleton<IStorageDataLayerProvider, ThreadSafeDataLayerProvider>();
		RegisterSingleton<IStorageDbInitializer, StorageDbInitializer>();
		RegisterScoped<ISearchResultStorageAsync, XpoSearchResultStorageAsync>();
		RegisterScoped<ISearchResultStorage, XpoSearchResultStorage>();
		RegisterScoped<IDocumentStorageProvider, XpoDocumentStorageProvider>();
		RegisterScoped<IExportedDocumentStorage, XpoExportedDocumentStorage>();
		RegisterScoped<IReportStorage, XpoReportStorage>();
		RegisterScoped<IReportStorageAsync, XpoReportStorageAsync>();
		return this;
	}

	public WebDocumentViewerConfigurationBuilder UseDistributedCache()
	{
		RegisterScoped<IDocumentPersistentStorage, DistributedCacheDocumentPersistentStorage>();
		RegisterScoped<IDocumentPersistentStorageAsync, DistributedCacheDocumentPersistentStorage>();
		RegisterScoped<IDocumentStorageProvider, DistributedCacheDocumentStorageProvider>();
		RegisterScoped<ISearchResultStorageAsync, DistributedCacheSearchResultStorageAsync>();
		RegisterScoped<ISearchResultStorage, DistributedCacheSearchResultStorage>();
		RegisterScoped<IExportedDocumentStorage, DistributedCacheExportedDocumentStorage>();
		RegisterScoped<IReportStorage, DistributedCacheReportStorage>();
		RegisterScoped<IReportStorageAsync, DistributedCacheReportStorageAsync>();
		return this;
	}

	public WebDocumentViewerConfigurationBuilder UseFileDocumentStorage(string workingDirectory, StorageSynchronizationMode storageSynchronizationMode)
	{
		CreateIfNotExists(workingDirectory);
		FileDocumentStorageSettings instance = new FileDocumentStorageSettings(workingDirectory);
		RegisterSingleton(instance);
		DocumentStorageSynchronizationSettings instance2 = new DocumentStorageSynchronizationSettings(storageSynchronizationMode);
		RegisterSingleton(instance2);
		RegisterScoped<ISearchResultStorageAsync, FileSearchResultStorageAsync>();
		RegisterScoped<ISearchResultStorage, FileSearchResultStorage>();
		RegisterScoped<IDocumentStorageProvider, FileDocumentStorageProvider>();
		RegisterSingleton<IDocumentPersistentStorage, FileDocumentStorage>();
		RegisterSingleton<IDocumentPersistentStorageAsync, FileDocumentStorage>();
		RegisterSingleton(new DocumentStorageSynchronizationSettings(storageSynchronizationMode));
		switch (storageSynchronizationMode)
		{
		case StorageSynchronizationMode.InterThread:
			RegisterSingleton<IDocumentStorageLockingService, InterThreadLockingService>();
			break;
		case StorageSynchronizationMode.InterProcess:
			RegisterTransient<IDocumentLockFileAccessor, DocumentLockFileAccessor>();
			RegisterScoped<IDocumentStorageLockingService, DocumentsInterServerFileLockingService>();
			break;
		default:
			throw new ArgumentException("Unsupported StorageSynchronizationMode value.", "storageSynchronizationMode");
		}
		return this;
	}

	public WebDocumentViewerConfigurationBuilder UseFileReportStorage(string workingDirectory)
	{
		UseFileReportStorage(workingDirectory, StorageSynchronizationMode.InterThread);
		return this;
	}

	public WebDocumentViewerConfigurationBuilder UseFileReportStorage(string workingDirectory, StorageSynchronizationMode storageSynchronizationMode)
	{
		CreateIfNotExists(workingDirectory);
		FileReportStorageSettings instance = new FileReportStorageSettings(workingDirectory);
		RegisterSingleton(instance);
		RegisterScoped<IReportStorage, FileReportStorage>();
		RegisterScoped<IReportStorageAsync, FileReportStorageAsync>();
		RegisterSingleton(new ReportStorageSynchronizationSettings(storageSynchronizationMode));
		switch (storageSynchronizationMode)
		{
		case StorageSynchronizationMode.InterThread:
			RegisterSingleton<IReportStorageLockingService, InterThreadLockingService>();
			break;
		case StorageSynchronizationMode.InterProcess:
			RegisterTransient<IReportLockFileAccessor, ReportLockFileAccessor>();
			RegisterScoped<IReportStorageLockingService, ReportsInterServerFileLockingService>();
			break;
		default:
			throw new ArgumentException("Unsupported StorageSynchronizationMode value.", "storageSynchronizationMode");
		}
		return this;
	}

	public WebDocumentViewerConfigurationBuilder UseFileExportedDocumentStorage(string workingDirectory)
	{
		UseFileExportedDocumentStorage(workingDirectory, StorageSynchronizationMode.InterThread);
		return this;
	}

	public WebDocumentViewerConfigurationBuilder UseFileExportedDocumentStorage(string workingDirectory, StorageSynchronizationMode storageSynchronizationMode)
	{
		CreateIfNotExists(workingDirectory);
		FileExportedDocumentStorageSettings instance = new FileExportedDocumentStorageSettings(workingDirectory);
		RegisterSingleton(instance);
		ExportedDocumentStorageSynchronizationSettings instance2 = new ExportedDocumentStorageSynchronizationSettings(storageSynchronizationMode);
		RegisterSingleton(instance2);
		RegisterScoped<IExportedDocumentStorage, FileExportedDocumentStorage>();
		RegisterSingleton(new ExportedDocumentStorageSynchronizationSettings(storageSynchronizationMode));
		switch (storageSynchronizationMode)
		{
		case StorageSynchronizationMode.InterThread:
			RegisterSingleton<IExportedDocumentStorageLockingService, InterThreadLockingService>();
			break;
		case StorageSynchronizationMode.InterProcess:
			RegisterTransient<IExportedDocumentLockFileAccessor, ExportedDocumentLockFileAccessor>();
			RegisterScoped<IExportedDocumentStorageLockingService, ExportedDocumentsInterServerFileLockingService>();
			break;
		default:
			throw new ArgumentException("Unsupported StorageSynchronizationMode value.", "storageSynchronizationMode");
		}
		return this;
	}

	private static void CreateIfNotExists(string workingDirectory)
	{
		if (!Directory.Exists(workingDirectory))
		{
			Directory.CreateDirectory(workingDirectory);
		}
	}

	public WebDocumentViewerConfigurationBuilder EnablePassingExportOptionsPasswordsToClient()
	{
		ExportingStrategy.AllowSendPasswordsToClient = true;
		return this;
	}

	public WebDocumentViewerConfigurationBuilder UseEmptyStoragesCleaner()
	{
		RegisterTransient<IStoragesCleaner, EmptyStoragesCleaner>();
		return this;
	}

	public WebDocumentViewerConfigurationBuilder RegisterWebDocumentViewerDrillThroughProcessor<T>() where T : class, IWebDocumentViewerDrillThroughProcessor
	{
		RegisterScoped<IWebDocumentViewerDrillThroughProcessor, T>();
		return this;
	}

	public WebDocumentViewerConfigurationBuilder RegisterConnectionProviderFactory<T>() where T : class, IConnectionProviderFactory
	{
		RegisterScoped<IConnectionProviderFactory, T>();
		return this;
	}

	public WebDocumentViewerConfigurationBuilder RegisterJsonDataConnectionProviderFactory<T>() where T : class, IJsonDataConnectionProviderFactory
	{
		RegisterScoped<IJsonDataConnectionProviderFactory, T>();
		return this;
	}

	public WebDocumentViewerConfigurationBuilder RegisterDBSchemaProviderExFactory<T>() where T : class, IDBSchemaProviderExFactory
	{
		RegisterScoped<IDBSchemaProviderExFactory, T>();
		return this;
	}

	public WebDocumentViewerConfigurationBuilder RegisterEFContextProviderFactory<T>() where T : class, IEFContextProviderFactory
	{
		RegisterScoped<IEFContextProviderFactory, T>();
		return this;
	}

	private void RegisterTransient<T, TImpl>() where TImpl : class, T
	{
		ReportingConfiguratorBase.RegisterTransient<T, TImpl>(ServiceCollection);
	}

	private void RegisterSingleton<T, TImpl>() where TImpl : class, T
	{
		ReportingConfiguratorBase.RegisterSingleton<T, TImpl>(ServiceCollection);
	}

	private void RegisterScoped<T, TImpl>() where TImpl : class, T
	{
		ReportingConfiguratorBase.RegisterScoped<T, TImpl>(ServiceCollection);
	}

	private void RegisterSingleton<T>(T instance)
	{
		ReportingConfiguratorBase.RegisterSingleton(ServiceCollection, instance);
	}
}
namespace DevExpress.AspNetCore.Reporting.Logging;

public class LoggerOptions
{
	public string Prefix { get; set; }

	public string Suffix { get; set; }

	public bool LogRequestId { get; set; }

	public bool LogTimeStamp { get; set; }

	public bool LogMachineName { get; set; }

	public bool LogThreadId { get; set; }

	public bool LogProcessId { get; set; }
}
using DevExpress.XtraReports.Web.Native.ClientControls;
using Microsoft.AspNetCore.Mvc;

namespace DevExpress.AspNetCore.Reporting.Native;

public class ActionResultWrapper : ActionResult
{
	protected readonly HttpActionResultBase response;

	public ActionResultWrapper(HttpActionResultBase response)
	{
		this.response = response;
	}

	public override void ExecuteResult(ActionContext actionContext)
	{
		response.Write(new WebApiHttpResponse(actionContext.HttpContext.Response));
	}
}
namespace DevExpress.AspNetCore.Reporting.Native;

public class ClientControlHtmlGenerator
{
	public const string SenderCreatedHandlerName = "assignGlobal";

	public static string GenerateHtmlElement(ClientControlSettingsBase settings, string skeletonClassName = null)
	{
		string text = (string.IsNullOrEmpty(settings.CssClassName) ? null : (" class=\"" + settings.CssClassName + "\""));
		string text2 = (string.IsNullOrEmpty(settings.Name) ? null : (" id=\"" + settings.Name + "\""));
		string text3 = (string.IsNullOrEmpty(settings.Width) ? null : ("width:" + settings.Width));
		string text4 = (string.IsNullOrEmpty(settings.Height) ? null : ("height:" + settings.Height));
		string arg = string.Join(";", text3, text4);
		string text5 = ((text3 == null && text4 == null) ? null : $" style=\"{arg}\"");
		string text6 = (string.IsNullOrEmpty(skeletonClassName) ? null : ("<div class=\"" + skeletonClassName + "\"></div>"));
		return $"<div{text2}{text}{text5}>{text6}</div>";
	}

	public static string GenerateLicenseTrigger(string href, string licensingDocHref, string subscriptions)
	{
		return string.Format("<dx-license-trigger buy-now=\"{0}\" licensing-doc=\"{1}\" version=\"{2}\" subscriptions=\"{3}\"></dx-license-trigger>", href, licensingDocHref, "26.1.6.0", subscriptions ?? string.Empty);
	}

	public static string GetBindingScriptElement(string clientSideClassName, string jsObject, string controlId, string nonce)
	{
		return "<script type=\"text/javascript\" nonce=\"" + nonce + "\" >\r\n(function(){var assignGlobal=function(sender){window['" + controlId + "']=sender;}; new " + clientSideClassName + "($(\"#" + controlId + "\")[0], " + jsObject + ").render();})()\r\n</script>";
	}
}
using System.ComponentModel;
using DevExpress.XtraReports.Web.ClientControls;

namespace DevExpress.AspNetCore.Reporting.Native;

public class ClientControlSettingsBase
{
	public string Name { get; set; }

	public string Nonce { get; set; }

	public string CssClassName { get; set; }

	public string Width { get; set; }

	public string Height { get; set; }

	public ClientSideModelSettings ClientSideModelSettings { get; private set; }

	public bool RightToLeft { get; set; }

	[EditorBrowsable(EditorBrowsableState.Never)]
	public bool AutoBind { get; set; }

	public ClientControlSettingsBase()
	{
		ClientSideModelSettings = new ClientSideModelSettings();
		AutoBind = true;
		RightToLeft = false;
		Width = "100%";
		Height = "100%";
	}
}
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using DevExpress.AspNetCore.Reporting.Native.Services;
using DevExpress.Web.Internal;
using DevExpress.XtraReports.Web.ClientControls;
using DevExpress.XtraReports.Web.Native;
using DevExpress.XtraReports.Web.Native.ClientControls;
using DevExpress.XtraReports.Web.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;

namespace DevExpress.AspNetCore.Reporting.Native;

public abstract class ControllerBase : Controller
{
	private readonly IMvcControllerService controllerService;

	protected ControllerBase(IMvcControllerService controllerService)
	{
		this.controllerService = controllerService;
		SecuritySettingsManager.UseStrict();
	}

	[Route("")]
	public virtual Task<IActionResult> Invoke()
	{
		return ProcessRequest();
	}

	[Route("GetLocalization")]
	[ResponseCache(Duration = int.MaxValue)]
	public virtual ActionResult GetLocalization()
	{
		string localizationJson = GetLocalizationJson();
		return Content(localizationJson, "application/json");
	}

	protected virtual string GetLocalizationJson()
	{
		return controllerService.GetLocalizationJson();
	}

	private NameValueCollection GetNameValuePair(IEnumerable<KeyValuePair<string, StringValues>> keyValuePairs)
	{
		NameValueCollection nameValueCollection = new NameValueCollection();
		foreach (KeyValuePair<string, StringValues> keyValuePair in keyValuePairs)
		{
			nameValueCollection[keyValuePair.Key] = keyValuePair.Value.ToString();
		}
		return nameValueCollection;
	}

	private string GetAllowedContentType()
	{
		return RequestContentTypeOption.RequestContentType switch
		{
			RequestContentType.Json => "application/json", 
			RequestContentType.FormUrlEncoded => "application/x-www-form-urlencoded", 
			_ => string.Empty, 
		};
	}

	protected async Task<IActionResult> ProcessRequest()
	{
		NameValueCollection nameValueCollection = new NameValueCollection();
		string contentType = HttpContext.Request.ContentType;
		try
		{
			if (HttpContext.Request.Method == "GET")
			{
				IEnumerable<KeyValuePair<string, StringValues>> query = HttpContext.Request.Query;
				nameValueCollection = GetNameValuePair(query);
			}
			else if (!string.IsNullOrEmpty(contentType))
			{
				string allowedContentType = GetAllowedContentType();
				if (string.IsNullOrEmpty(allowedContentType) || !contentType.StartsWith(allowedContentType))
				{
					return StatusCode(415, "Unsupported Media Type");
				}
				if (contentType.StartsWith("application/x-www-form-urlencoded"))
				{
					nameValueCollection = GetNameValuePair(await HttpContext.Request.ReadFormAsync().ConfigureAwait(continueOnCapturedContext: false));
				}
				else if (contentType.StartsWith("application/json"))
				{
					using StreamReader reader = new StreamReader(HttpContext.Request.Body);
					JsonDocument jsonDocument = JsonDocument.Parse(await reader.ReadToEndAsync().ConfigureAwait(continueOnCapturedContext: false));
					foreach (JsonProperty item in jsonDocument.RootElement.EnumerateObject())
					{
						nameValueCollection[item.Name] = item.Value.ToString();
					}
				}
			}
			controllerService.PreProcessRequest(nameValueCollection, HttpContext.Request.Method);
			HttpActionResultBase httpActionResultBase = await controllerService.ProcessRequestAsync(nameValueCollection).ConfigureAwait(continueOnCapturedContext: false);
			if (httpActionResultBase is BinaryHttpActionResult binaryHttpActionResult)
			{
				HeaderUtils.AddHeader(Response, Microsoft.Net.Http.Headers.HeaderNames.XContentTypeOptions, "nosniff");
				if (!string.IsNullOrEmpty(binaryHttpActionResult.FileName) && !string.IsNullOrEmpty(binaryHttpActionResult.ContentDisposition))
				{
					ContentDispositionHeaderValue contentDispositionHeaderValue = new ContentDispositionHeaderValue(binaryHttpActionResult.ContentDisposition);
					contentDispositionHeaderValue.SetHttpFileName(binaryHttpActionResult.FileName);
					contentDispositionHeaderValue.SetMimeFileName(binaryHttpActionResult.FileName);
					string value = Uri.EscapeDataString(binaryHttpActionResult.FileName);
					HeaderUtils.AddHeader(Response, Microsoft.Net.Http.Headers.HeaderNames.ContentDisposition, $"{contentDispositionHeaderValue}; filename*=UTF-8''{value}");
					HeaderUtils.AddHeader(Response, Microsoft.Net.Http.Headers.HeaderNames.AccessControlExposeHeaders, Microsoft.Net.Http.Headers.HeaderNames.ContentDisposition);
				}
				FileContentResult fileContentResult = new FileContentResult(binaryHttpActionResult.Bytes, binaryHttpActionResult.ContentType);
				if (!binaryHttpActionResult.Inline && !string.IsNullOrEmpty(binaryHttpActionResult.FileName))
				{
					fileContentResult.FileDownloadName = binaryHttpActionResult.FileName;
				}
				return fileContentResult;
			}
			return GenerateActionResult(httpActionResultBase);
		}
		catch (Exception e)
		{
			return GenerateActionResult(JsonHttpActionResult.CreateFromError(controllerService.GetExceptionMessage(e)));
		}
	}

	private IActionResult GenerateActionResult(HttpActionResultBase result)
	{
		if (result is IJsonContentResult jsonContentResult)
		{
			foreach (KeyValuePair<string, string> header in result.Headers)
			{
				HeaderUtils.AddHeader(Response, header.Key, header.Value);
			}
			ContentResult contentResult = Content(jsonContentResult.Stringify(), result.ContentType);
			contentResult.StatusCode = (int)result.Status;
			return contentResult;
		}
		return new ActionResultWrapper(result);
	}
}
using System;
using System.IO;
using System.Text.Encodings.Web;
using DevExpress.Utils;
using DevExpress.XtraReports.Web.ReportDesigner;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace DevExpress.AspNetCore.Reporting.Native;

public abstract class HtmlContentBuilderBase<TSettings, TImpl> : IHtmlContent where TSettings : ClientControlSettingsBase, new() where TImpl : HtmlContentBuilderBase<TSettings, TImpl>
{
	private readonly HtmlContentBuilder htmlContentBuilder = new HtmlContentBuilder();

	protected const string BindingContextKey = "$data";

	protected IHtmlHelper HtmlHelper { get; private set; }

	protected IServiceProvider ServiceProvider
	{
		get
		{
			if (HtmlHelper == null)
			{
				return DefaultReportDesignerContainer.Current;
			}
			return HtmlHelper.ViewContext.HttpContext.RequestServices;
		}
	}

	protected virtual TSettings Settings { get; } = new TSettings();

	protected abstract string ClientSideClassName { get; }

	protected abstract string SkeletonClassName { get; }

	protected string PropertyNameToBind { get; set; } = "$data";

	protected abstract string CreateJsObject();

	public HtmlContentBuilderBase(IHtmlHelper htmlHelper)
	{
		HtmlHelper = htmlHelper;
	}

	public void WriteTo(TextWriter writer, HtmlEncoder encoder)
	{
		UpdateInnerState();
		htmlContentBuilder.WriteTo(writer, encoder);
	}

	public HtmlContentBuilder Build(string deprecated = "")
	{
		if (Settings.AutoBind)
		{
			return htmlContentBuilder;
		}
		Guard.ArgumentIsNotNullOrEmpty(Settings.Name, "Name");
		return GenerateDiv(htmlContentBuilder);
	}

	public HtmlContentBuilder RenderHtml()
	{
		Settings.AutoBind = false;
		return GenerateDiv(htmlContentBuilder);
	}

	public HtmlContentBuilder RenderHtml(string propertyNameToBind)
	{
		if (!string.IsNullOrEmpty(propertyNameToBind))
		{
			PropertyNameToBind = propertyNameToBind;
		}
		return RenderHtml();
	}

	public HtmlContentBuilder RenderScripts()
	{
		string jsObject = ((PropertyNameToBind == "$data") ? CreateJsObject() : ("{ " + PropertyNameToBind + ": " + CreateJsObject() + " }"));
		string bindingScriptElement = ClientControlHtmlGenerator.GetBindingScriptElement(ClientSideClassName, jsObject, Settings.Name, Settings.Nonce);
		htmlContentBuilder.AppendHtmlLine(bindingScriptElement);
		return htmlContentBuilder;
	}

	public HtmlContentBuilder RenderScripts(bool jsonModelOnly)
	{
		if (!jsonModelOnly)
		{
			return RenderScripts();
		}
		htmlContentBuilder.AppendHtmlLine(CreateJsObject());
		return htmlContentBuilder;
	}

	private HtmlContentBuilder GenerateDiv(HtmlContentBuilder builder)
	{
		GenerateHtmlTemplates(builder);
		builder.AppendHtmlLine(ClientControlHtmlGenerator.GenerateHtmlElement(Settings, SkeletonClassName));
		return builder;
	}

	protected void UpdateInnerState()
	{
		htmlContentBuilder.Clear();
		if (Settings.AutoBind)
		{
			GenerateDiv(htmlContentBuilder);
			RenderScripts();
		}
		else
		{
			RenderScripts(jsonModelOnly: true);
		}
	}

	protected virtual void GenerateHtmlTemplates(HtmlContentBuilder builder)
	{
	}
}
using System;
using System.Runtime.InteropServices;
using DevExpress.AspNetCore.Internal;
using DevExpress.AspNetCore.Reporting.Logging;
using DevExpress.AspNetCore.Reporting.Native.Localization;
using DevExpress.AspNetCore.Reporting.Native.Services;
using DevExpress.AspNetCore.Reporting.QueryBuilder.Native.Services;
using DevExpress.AspNetCore.Reporting.ReportDesigner.Native;
using DevExpress.AspNetCore.Reporting.ReportDesigner.Native.Services;
using DevExpress.AspNetCore.Reporting.WebDocumentViewer.Native.Services;
using DevExpress.DataAccess;
using DevExpress.DataAccess.Native;
using DevExpress.DataAccess.Native.Web;
using DevExpress.Utils;
using DevExpress.Utils.Url;
using DevExpress.Web.Internal;
using DevExpress.XtraReports.Web.Native.ClientControls.Services;
using DevExpress.XtraReports.Web.Native.ClientControls.Services.NetCore;
using DevExpress.XtraReports.Web.QueryBuilder;
using DevExpress.XtraReports.Web.QueryBuilder.Native.Services;
using DevExpress.XtraReports.Web.ReportDesigner;
using DevExpress.XtraReports.Web.ReportDesigner.Native.Services;
using DevExpress.XtraReports.Web.WebDocumentViewer;
using DevExpress.XtraReports.Web.WebDocumentViewer.Native.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace DevExpress.AspNetCore.Reporting.Native;

public class ReportingConfigurator : ReportingConfiguratorBase, IServiceRegistrator, IApplicationConfigurator
{
	private readonly object sync = new object();

	internal static IStoragesCleaner StoragesCleaner { get; set; }

	void IServiceRegistrator.Register(IServiceCollection services)
	{
		ReportingConfiguratorBase.Register(services);
		services.AddOptions();
		services.AddScoped<LoggerOptions>();
		services.AddScoped<ILoggerService, Logger>();
		services.AddScoped<IWebDocumentViewerMvcControllerService, WebDocumentViewerMvcControllerService>();
		services.AddScoped<IReportDesignerMvcControllerService, ReportDesignerMvcControllerService>();
		services.AddScoped<IQueryBuilderMvcControllerService, QueryBuilderMvcControllerService>();
		services.AddScoped<IScopedServiceProviderFactory, ScopedServiceProviderFactory>();
		services.AddTransient<IJSContentGenerator<QueryBuilderModel>, DevExpress.AspNetCore.Reporting.QueryBuilder.Native.Services.QueryBuilderJSContentGenerator>();
		services.AddTransient<IWebDocumentViewerUriProvider, UriProvider>();
		services.AddTransient<IReportDesignerUriProvider, UriProvider>();
		services.AddSingleton<IWebDocumentViewerWebResourcesService, WebResourcesService>();
		services.AddSingleton<IQueryBuilderWebResourcesService, WebResourcesService>();
		services.AddSingleton<IReportDesignerWebResourcesService, WebResourcesService>();
		services.AddTransient<IQueryBuilderUriProvider, UriProvider>();
		services.AddTransient<IEncodingService, AspNetCoreEncodingService>();
		services.AddTransient<IGuidGenerator, GuidGenerator>();
		services.AddDataProtection();
		services.AddLogging();
		services.AddSingleton((Func<IServiceProvider, ISecureDataConverter>)((IServiceProvider serviceProvider) => AspNetCoreSecureDataConverterFactory.Create(serviceProvider.GetService<IDataProtectionProvider>())));
		services.AddSingleton<IDataSourceProtectorService, DataSourceProtectorService>();
		services.AddSingleton<IDataSourceProtectionService, StubDataSourceProtectionService>();
		services.AddSingleton<ILocalizerService, AspNetCoreReportsLocalizer>();
		services.AddSingleton<ISqlDataSourceConnectionParametersPatcher, SqlDataSourceConnectionParametersPatcher>();
		services.AddSingleton((IConfigConnectionStringProvider)new ConfigConnectionStringProviderProxy());
		services.AddScoped<IReportSqlDataSourceWizardService, CoreReportDesignerSqlDataSourceWizardService>();
		services.AddScoped<ISqlDataSourceWizardService, CoreReportDesignerSqlDataSourceWizardService>();
		services.AddScoped<IStoragesCleaner, AspNetCoreThreadingTimerStoragesCleaner>();
		string text = AppDomain.CurrentDomain.GetData("DXResourceDirectory") as string;
		if (!string.IsNullOrEmpty(text))
		{
			services.AddSingleton((UrlResolver)new RelativeUrlResolver(text));
		}
		else
		{
			services.AddScoped<UrlResolver, WebDocumentViewerUrlResolver>();
		}
		services.AddScoped<IReportScriptsService, CoreReportScriptsService>();
		services.AddScoped<IReportDesignerLocalizationInfoProvider, ReportDesignerLocalizationInfoProviderPlatform>();
		services.TryAddSingleton<IActionContextAccessor, ActionContextAccessor>();
		services.TryAddSingleton<IHttpContextAccessor, HttpContextAccessor>();
		services.AddTransient<IConfigureOptions<MvcOptions>, MvcOptionsVerifyReportingControllers>();
	}

	public void Configure(IApplicationBuilder applicationBuilder)
	{
		IServiceProvider provider = (DefaultQueryBuilderContainer.Current = (DefaultWebDocumentViewerContainer.Current = (DefaultReportDesignerContainer.Current = applicationBuilder.ApplicationServices)));
		AspNetCoreRuntimeConnectionStringsProvider.StaticInitialize(provider.GetService<IWebHostEnvironment>(), provider.GetService<IConfiguration>());
		lock (sync)
		{
			StoragesCleaner = StoragesCleaner ?? provider.CreateScope().ServiceProvider.GetService<IStoragesCleaner>();
		}
		StoragesCleaner.SafeStart();
	}

	protected virtual bool IsWindowsPlatform()
	{
		return RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
	}
}
using System.IO;
using System.Threading.Tasks;
using DevExpress.Web.Internal;
using DevExpress.XtraReports.Web.Native.ClientControls;
using Microsoft.AspNetCore.Http;

namespace DevExpress.AspNetCore.Reporting.Native;

public class WebApiHttpResponse : IHttpResponse
{
	private readonly HttpResponse response;

	public int StatusCode
	{
		get
		{
			return response.StatusCode;
		}
		set
		{
			response.StatusCode = value;
		}
	}

	public string ContentType
	{
		get
		{
			return response.ContentType;
		}
		set
		{
			response.ContentType = value;
		}
	}

	public WebApiHttpResponse(HttpResponse response)
	{
		this.response = response;
	}

	public void AddHeader(string key, string value)
	{
		HeaderUtils.AddHeader(response, key, value);
	}

	public void BinaryWrite(byte[] bytes)
	{
		using MemoryStream memoryStream = new MemoryStream(bytes);
		memoryStream.WriteTo(response.Body);
	}

	public Task WriteAsync(string content)
	{
		return response.WriteAsync(content);
	}
}
using DevExpress.Utils.Localization;
using DevExpress.Web.Localization;
using DevExpress.XtraReports.Web.Localization;
using DevExpress.XtraReports.Web.Native.ClientControls.Services;

namespace DevExpress.AspNetCore.Reporting.Native.Localization;

public class AspNetCoreReportsLocalizer : ASPxReportsLocalizerBase, ILocalizerService
{
	static AspNetCoreReportsLocalizer()
	{
		XtraLocalizer<ASPxReportsStringId>.SetActiveLocalizerProvider(new ASPxActiveLocalizerProvider<ASPxReportsStringId>(CreateResLocalizerInstance));
	}

	private static XtraLocalizer<ASPxReportsStringId> CreateResLocalizerInstance()
	{
		return new AspNetCoreReportsResLocalizer();
	}

	public new static string GetString(ASPxReportsStringId id)
	{
		return ASPxReportsLocalizerBase.GetString(id);
	}

	public override XtraLocalizer<ASPxReportsStringId> CreateResXLocalizer()
	{
		return CreateResLocalizerInstance();
	}
}
using DevExpress.Utils.Localization;
using DevExpress.Web.Localization;
using DevExpress.XtraReports.Web.Localization;

namespace DevExpress.AspNetCore.Reporting.Native.Localization;

public class AspNetCoreReportsResLocalizer : ASPxResLocalizerBase<ASPxReportsStringId>
{
	protected override string GlobalResourceAssemblyName => "DevExpress.XtraReports.v26.1.Web";

	protected override string ResxName => "DevExpress.XtraReports.Web.LocalizationRes";

	public AspNetCoreReportsResLocalizer()
		: base((XtraLocalizer<ASPxReportsStringId>)new AspNetCoreReportsLocalizer())
	{
	}
}
using System.Collections;
using System.Text;
using System.Text.Encodings.Web;
using DevExpress.Web.Internal;
using DevExpress.XtraReports.Web.Native.ClientControls.Services;

namespace DevExpress.AspNetCore.Reporting.Native.Services;

public class AspNetCoreEncodingService : IEncodingService
{
	public string EncodeJavaScriptString(string javascriptCode)
	{
		if (javascriptCode == null)
		{
			return "\"\"";
		}
		return "\"" + JavaScriptEncoder.Default.Encode(javascriptCode) + "\"";
	}

	public void AppendDictionary(StringBuilder stb, IDictionary dictionary, bool useDoubleQuotesMark)
	{
		JSONOptions opts = new JSONOptions
		{
			AddRoundBrackets = false,
			DateFormat = JSONDateFormat.JSDateExtended,
			NullValueFormat = JSONNullValueFormat.Null,
			UseDoubleQuotesMark = useDoubleQuotesMark
		};
		HtmlConvertor.ToJSON(stb, dictionary, opts);
	}

	public void AppendDictionary(StringBuilder stb, IDictionary dictionary)
	{
		AppendDictionary(stb, dictionary, useDoubleQuotesMark: true);
	}
}
using DevExpress.Web.Internal;
using Microsoft.AspNetCore.DataProtection;

namespace DevExpress.AspNetCore.Reporting.Native.Services;

internal static class AspNetCoreSecureDataConverterFactory
{
	private const string DataProtectorPurpose = "DevExpress.Reporting.DataSourceProtector";

	public static AspNetCoreSecureDataConverter Create(IDataProtectionProvider protectionProvider)
	{
		return new AspNetCoreSecureDataConverter(protectionProvider, "DevExpress.Reporting.DataSourceProtector");
	}
}
using System;
using System.Threading;
using System.Threading.Tasks;
using DevExpress.XtraReports.Web.Native.ClientControls.Services;
using DevExpress.XtraReports.Web.WebDocumentViewer;
using DevExpress.XtraReports.Web.WebDocumentViewer.Native.Services;

namespace DevExpress.AspNetCore.Reporting.Native.Services;

public sealed class AspNetCoreThreadingTimerStoragesCleaner : IStoragesCleaner, IDisposable
{
	private readonly object syncRoot = new object();

	private readonly StorageCleanerSettings storageSettings;

	private readonly CacheCleanerSettings cacheSettings;

	private readonly IReportManagementServiceAsync reportManagementService;

	private readonly IReportStorage reportStorage;

	private readonly IDocumentStorageAsync documentStorage;

	private readonly ICooledDocumentRegistry cooledDocumentRegistry;

	private readonly ISearchResultStorageAsync searchResultStorageAsync;

	private readonly IExportedDocumentStorage exportedDocumnetsStorage;

	private readonly WebDocumentViewerOperationLogger operationLogger;

	private readonly ILoggerService logger;

	private bool started;

	private bool storageTimerStarted;

	private bool cacheTimerStarted;

	private Timer storageTimer;

	private Timer cacheTimer;

	public AspNetCoreThreadingTimerStoragesCleaner(StorageCleanerSettings storageSettings, CacheCleanerSettings cacheSettings, IReportManagementServiceAsync reportManagementService, IDocumentStorageAsync documentStorage, IReportStorage reportStorage, IExportedDocumentStorage exportedDocumnetsStorage, WebDocumentViewerOperationLogger operationLogger, ILoggerService logger, ISearchResultStorageAsync searchResultStorageAsync, ICooledDocumentRegistry cooledDocumentRegistry)
	{
		this.storageSettings = storageSettings;
		this.cacheSettings = cacheSettings;
		this.reportStorage = reportStorage;
		this.documentStorage = documentStorage;
		this.cooledDocumentRegistry = cooledDocumentRegistry;
		this.reportManagementService = reportManagementService;
		this.exportedDocumnetsStorage = exportedDocumnetsStorage;
		this.operationLogger = operationLogger;
		this.logger = logger;
		this.searchResultStorageAsync = searchResultStorageAsync;
	}

	public void SafeStart()
	{
		if (started)
		{
			return;
		}
		lock (syncRoot)
		{
			if (!started)
			{
				StartCore();
				started = true;
			}
		}
	}

	private void StartCore()
	{
		logger.LogInfo(GetType().Name + ".StartCore");
		storageTimer = new Timer(async (object? _) =>
		{
			await ClearAsync().ConfigureAwait(continueOnCapturedContext: false);
		}, null, storageSettings.DueTime, storageSettings.Period);
		cacheTimer = new Timer((object? _) =>
		{
			ClearCache();
		}, null, cacheSettings.DueTime, cacheSettings.Period);
	}

	internal async Task ClearAsync()
	{
		if (storageTimerStarted)
		{
			return;
		}
		try
		{
			storageTimerStarted = true;
			logger.LogTrace(GetType().Name + ".ClearAsync");
			await ClearCoreAsync("ReportStorage", reportStorage.ClearAsync, storageSettings.ReportTimeToLive).ConfigureAwait(continueOnCapturedContext: false);
			await ClearCoreAsync("DocumentStorage", documentStorage.ClearAsync, storageSettings.DocumentTimeToLive).ConfigureAwait(continueOnCapturedContext: false);
			await ClearCoreAsync("SearchResultStorage", searchResultStorageAsync.ClearAsync, storageSettings.SearchResultsTimeToLive).ConfigureAwait(continueOnCapturedContext: false);
			ClearCore("ExportedDocumentStorage", exportedDocumnetsStorage.Clear, storageSettings.ExportedDocumentTimeToLive);
		}
		finally
		{
			storageTimerStarted = false;
		}
	}

	internal void ClearCache()
	{
		if (cacheTimerStarted)
		{
			return;
		}
		try
		{
			cacheTimerStarted = true;
			logger.LogTrace(GetType().Name + ".ClearCache");
			ClearCore("ReportCache", reportManagementService.Clear, cacheSettings.ReportTimeToLive);
			ClearCore("DocumentCache", documentStorage.ClearCache, cacheSettings.DocumentTimeToLive);
			ClearCore("CooledDocumentRegistry", cooledDocumentRegistry.Clear, cacheSettings.CooledDocumentTimeToLive);
			operationLogger.CacheCleaned();
		}
		finally
		{
			cacheTimerStarted = false;
		}
	}

	private void ClearCore(string containerName, Action<TimeSpan> clearMethod, TimeSpan timeToLive)
	{
		try
		{
			clearMethod(timeToLive);
		}
		catch (Exception exception)
		{
			logger.LogError(exception, $"Cleaner - Cannot clear the {containerName} container");
		}
	}

	private async Task ClearCoreAsync(string containerName, Func<TimeSpan, Task> clearMethod, TimeSpan timeToLive)
	{
		try
		{
			await clearMethod(timeToLive).ConfigureAwait(continueOnCapturedContext: false);
		}
		catch (Exception exception)
		{
			logger.LogError(exception, $"Cleaner - Cannot clear the {containerName} container");
		}
	}

	public void Dispose()
	{
		storageTimer?.Dispose();
		cacheTimer?.Dispose();
	}
}
using System;
using System.Collections.Specialized;
using System.Threading.Tasks;
using DevExpress.XtraReports.Web.Native.ClientControls;

namespace DevExpress.AspNetCore.Reporting.Native.Services;

public interface IMvcControllerService
{
	string GetLocalizationJson();

	Task<HttpActionResultBase> ProcessRequestAsync(NameValueCollection query);

	string GetExceptionMessage(Exception e);

	void PreProcessRequest(NameValueCollection query, string method);
}
using System.Collections.Generic;
using System.Text;
using DevExpress.DataAccess;
using DevExpress.Web.Resources.Native;
using DevExpress.XtraReports.Web.Native.ClientControls;
using DevExpress.XtraReports.Web.Native.ClientControls.Services;
using DevExpress.XtraReports.Web.Native.ClientControls.Services.NetCore;

namespace DevExpress.AspNetCore.Reporting.Native.Services;

public static class LocalizationInitializer
{
	public static Dictionary<string, string> GetLocalization(ILocalizationInfoProvider localizationInfoProvider)
	{
		return LocalizationInitializerBase.GetLocalization(localizationInfoProvider, new LocalizationFilesSet(typeof(ResFinder)));
	}

	public static string GetLocalizationJson(ILocalizationInfoProvider localizationInfoProvider, IEncodingService encodingService)
	{
		StringBuilder stringBuilder = new StringBuilder();
		JsJsonObjectGenerator jsJsonObjectGenerator = new JsJsonObjectGenerator(stringBuilder, encodingService);
		jsJsonObjectGenerator.AppendDictionary("messages", GetLocalization(localizationInfoProvider)).Close();
		return stringBuilder.ToString();
	}
}
using System.Collections.Generic;
using System.Text;
using DevExpress.DataAccess;
using DevExpress.Web.Resources.Native;
using DevExpress.XtraReports.Web.Native.ClientControls;
using DevExpress.XtraReports.Web.Native.ClientControls.Services;
using DevExpress.XtraReports.Web.Native.ClientControls.Services.NetCore;

namespace DevExpress.AspNetCore.Reporting.Native.Services;

public static class LocalizationInitializer
{
	public static Dictionary<string, string> GetLocalization(ILocalizationInfoProvider localizationInfoProvider)
	{
		return LocalizationInitializerBase.GetLocalization(localizationInfoProvider, new LocalizationFilesSet(typeof(ResFinder)));
	}

	public static string GetLocalizationJson(ILocalizationInfoProvider localizationInfoProvider, IEncodingService encodingService)
	{
		StringBuilder stringBuilder = new StringBuilder();
		JsJsonObjectGenerator jsJsonObjectGenerator = new JsJsonObjectGenerator(stringBuilder, encodingService);
		jsJsonObjectGenerator.AppendDictionary("messages", GetLocalization(localizationInfoProvider)).Close();
		return stringBuilder.ToString();
	}
}
using System;
using System.Collections.Specialized;
using System.Threading.Tasks;
using DevExpress.XtraReports.Web.ClientControls;
using DevExpress.XtraReports.Web.Extensions.Options;
using DevExpress.XtraReports.Web.Native.ClientControls;
using DevExpress.XtraReports.Web.Native.ClientControls.Services;
using Microsoft.Extensions.Options;

namespace DevExpress.AspNetCore.Reporting.Native.Services;

public abstract class MvcControllerServiceBase : IMvcControllerService
{
	private readonly IRequestManagerAsync requestManager;

	private readonly ILocalizationInfoProvider localizationInfoProvider;

	private readonly IEncodingService encodingService;

	private readonly IExceptionHandler exceptionHandler;

	private readonly ILoggerService logger;

	private readonly DevelopmentModeOptions developmentModeOptions;

	public MvcControllerServiceBase(IRequestManagerAsync requestManager, ILocalizationInfoProvider localizationInfoProvider, IEncodingService encodingService, IExceptionHandler exceptionHandler, ILoggerService logger, IOptions<DevelopmentModeOptions> developmentModeOptions)
	{
		this.requestManager = requestManager;
		this.localizationInfoProvider = localizationInfoProvider;
		this.encodingService = encodingService;
		this.exceptionHandler = exceptionHandler;
		this.logger = logger;
		this.developmentModeOptions = developmentModeOptions.Value;
	}

	public virtual string GetLocalizationJson()
	{
		return LocalizationInitializer.GetLocalizationJson(localizationInfoProvider, encodingService);
	}

	public virtual void PreProcessRequest(NameValueCollection query, string method)
	{
		if (developmentModeOptions.Enabled && developmentModeOptions.CheckClientLibraryVersions && method == "POST")
		{
			ClientServerVersionValidator.Validate(query["dxversions"], logger);
		}
	}

	public virtual Task<HttpActionResultBase> ProcessRequestAsync(NameValueCollection query)
	{
		return requestManager.ProcessRequestAsync(query);
	}

	public virtual string GetExceptionMessage(Exception e)
	{
		LoggerService.InternalInstance?.Error(e, "MvcControllerServiceBase.GetExceptionMessage");
		return exceptionHandler.GetExceptionMessage(e);
	}
}
using System.Linq;
using System.Reflection;
using DevExpress.AspNetCore.Reporting.WebDocumentViewer;
using DevExpress.XtraReports.Web.Native.ClientControls;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Options;

namespace DevExpress.AspNetCore.Reporting.Native.Services;

internal class MvcOptionsVerifyReportingControllers : IConfigureOptions<MvcOptions>
{
	private readonly ApplicationPartManager partManager;

	private readonly IOptions<AspNetCoreControllersOptions> aspNetCoreControllersOptions;

	public MvcOptionsVerifyReportingControllers(ApplicationPartManager partManager, IOptions<AspNetCoreControllersOptions> aspNetCoreControllersOptions)
	{
		this.partManager = partManager;
		this.aspNetCoreControllersOptions = aspNetCoreControllersOptions;
	}

	public void Configure(MvcOptions options)
	{
		if (aspNetCoreControllersOptions.Value.Enabled)
		{
			ControllerFeature controllerFeature = new ControllerFeature();
			partManager.PopulateFeature(controllerFeature);
			if (!controllerFeature.Controllers.Any((TypeInfo x) => typeof(WebDocumentViewerController).IsAssignableFrom(x)))
			{
				throw new ReportingConfigurationException("Cannot find a custom WebDocumentViewerController class descendant. Review the following document for more information: https://go.devexpress.com/Reporting_BC1019255.aspx");
			}
		}
	}
}
using System;
using DevExpress.XtraReports.Web.Native.ClientControls.Services;
using Microsoft.Extensions.DependencyInjection;

namespace DevExpress.AspNetCore.Reporting.Native.Services;

public class ScopedServiceProvider : IScopedServiceProvider, IDisposable
{
	private readonly IServiceScope scope;

	public T GetService<T>()
	{
		return scope.ServiceProvider.GetRequiredService<T>();
	}

	public ScopedServiceProvider(IServiceScope scope)
	{
		this.scope = scope;
	}

	public void Dispose()
	{
		scope.Dispose();
	}
}
using System;
using DevExpress.XtraReports.Web.Native.ClientControls.Services;
using Microsoft.Extensions.DependencyInjection;

namespace DevExpress.AspNetCore.Reporting.Native.Services;

public class ScopedServiceProviderFactory : IScopedServiceProviderFactory
{
	private readonly IServiceProvider serviceProvider;

	public ScopedServiceProviderFactory(IServiceProvider serviceProvider)
	{
		this.serviceProvider = serviceProvider;
	}

	public IScopedServiceProvider Create()
	{
		return new ScopedServiceProvider(serviceProvider.CreateScope());
	}
}
using DevExpress.XtraReports.Web.Native.ClientControls.Services;
using DevExpress.XtraReports.Web.QueryBuilder.Native.Services;
using DevExpress.XtraReports.Web.ReportDesigner.Native.Services;
using DevExpress.XtraReports.Web.WebDocumentViewer.Native.Services;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.Routing;

namespace DevExpress.AspNetCore.Reporting.Native.Services;

public class UriProvider : UriProviderServiceBase, IWebDocumentViewerUriProvider, IUriProviderService, IReportDesignerUriProvider, IQueryBuilderUriProvider
{
	public UriProvider(IUrlHelperFactory urlHelper, IActionContextAccessor actionContextAccessor)
		: base(urlHelper, actionContextAccessor)
	{
	}

	public string GetAbsoluteUri(string relativePath)
	{
		return GetUri(relativePath, absoluteUriRequested: true);
	}

	public string GetUri(string relativePath)
	{
		return GetUri(relativePath, absoluteUriRequested: true);
	}
}
using System;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.Routing;

namespace DevExpress.AspNetCore.Reporting.Native.Services;

public abstract class UriProviderServiceBase
{
	private readonly IUrlHelperFactory urlHelperFactory;

	private readonly IActionContextAccessor actionContextAccessor;

	public UriProviderServiceBase(IUrlHelperFactory urlHelperFactory, IActionContextAccessor actionContextAccessor)
	{
		this.urlHelperFactory = urlHelperFactory;
		this.actionContextAccessor = actionContextAccessor;
	}

	protected string GetUri(string relativePath, bool absoluteUriRequested)
	{
		if (string.IsNullOrEmpty(relativePath))
		{
			return relativePath;
		}
		if (!absoluteUriRequested)
		{
			return relativePath;
		}
		if (relativePath.StartsWith('/'))
		{
			return relativePath;
		}
		if (!Uri.TryCreate(relativePath, UriKind.RelativeOrAbsolute, out Uri result) || !result.IsAbsoluteUri)
		{
			ActionContext actionContext = actionContextAccessor.ActionContext;
			if (actionContext == null)
			{
				return "/" + relativePath;
			}
			IUrlHelper urlHelper = urlHelperFactory.GetUrlHelper(actionContext);
			return urlHelper.Content("~/" + relativePath.TrimStart('~', '/'));
		}
		return relativePath;
	}
}
using System;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.Routing;

namespace DevExpress.AspNetCore.Reporting.Native.Services;

public abstract class UriProviderServiceBase
{
	private readonly IUrlHelperFactory urlHelperFactory;

	private readonly IActionContextAccessor actionContextAccessor;

	public UriProviderServiceBase(IUrlHelperFactory urlHelperFactory, IActionContextAccessor actionContextAccessor)
	{
		this.urlHelperFactory = urlHelperFactory;
		this.actionContextAccessor = actionContextAccessor;
	}

	protected string GetUri(string relativePath, bool absoluteUriRequested)
	{
		if (string.IsNullOrEmpty(relativePath))
		{
			return relativePath;
		}
		if (!absoluteUriRequested)
		{
			return relativePath;
		}
		if (relativePath.StartsWith('/'))
		{
			return relativePath;
		}
		if (!Uri.TryCreate(relativePath, UriKind.RelativeOrAbsolute, out Uri result) || !result.IsAbsoluteUri)
		{
			ActionContext actionContext = actionContextAccessor.ActionContext;
			if (actionContext == null)
			{
				return "/" + relativePath;
			}
			IUrlHelper urlHelper = urlHelperFactory.GetUrlHelper(actionContext);
			return urlHelper.Content("~/" + relativePath.TrimStart('~', '/'));
		}
		return relativePath;
	}
}
using System;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.Routing;

namespace DevExpress.AspNetCore.Reporting.Native.Services;

public abstract class UriProviderServiceBase
{
	private readonly IUrlHelperFactory urlHelperFactory;

	private readonly IActionContextAccessor actionContextAccessor;

	public UriProviderServiceBase(IUrlHelperFactory urlHelperFactory, IActionContextAccessor actionContextAccessor)
	{
		this.urlHelperFactory = urlHelperFactory;
		this.actionContextAccessor = actionContextAccessor;
	}

	protected string GetUri(string relativePath, bool absoluteUriRequested)
	{
		if (string.IsNullOrEmpty(relativePath))
		{
			return relativePath;
		}
		if (!absoluteUriRequested)
		{
			return relativePath;
		}
		if (relativePath.StartsWith('/'))
		{
			return relativePath;
		}
		if (!Uri.TryCreate(relativePath, UriKind.RelativeOrAbsolute, out Uri result) || !result.IsAbsoluteUri)
		{
			ActionContext actionContext = actionContextAccessor.ActionContext;
			if (actionContext == null)
			{
				return "/" + relativePath;
			}
			IUrlHelper urlHelper = urlHelperFactory.GetUrlHelper(actionContext);
			return urlHelper.Content("~/" + relativePath.TrimStart('~', '/'));
		}
		return relativePath;
	}
}
using DevExpress.Utils.Url;
using Microsoft.AspNetCore.Hosting;

namespace DevExpress.AspNetCore.Reporting.Native.Services;

public class WebDocumentViewerUrlResolver : FileUrlResolver
{
	private IWebHostEnvironment hostingEnvironment;

	public WebDocumentViewerUrlResolver(IWebHostEnvironment hostingEnvironment)
		: base(hostingEnvironment?.ContentRootPath)
	{
		this.hostingEnvironment = hostingEnvironment;
	}
}
using System.Collections.Generic;
using DevExpress.Web.Resources;
using DevExpress.XtraReports.Web.Native.ClientControls;
using DevExpress.XtraReports.Web.Native.ClientControls.Services.NetCore;

namespace DevExpress.AspNetCore.Reporting.Native.Services;

public class WebResourcesService : DefaultWebResourcesService
{
	public override string GetCldrDataJson(string cultureName, string twoLetterISOLanguageName)
	{
		return CldrDataUtils.GetCldrDataJson(cultureName, twoLetterISOLanguageName);
	}

	public override string GetSupplementalJson()
	{
		return CldrDataUtils.GetSupplementalJson();
	}

	protected override Dictionary<string, string> GetLocalizationCore(ILocalizationInfoProvider provider)
	{
		return LocalizationInitializer.GetLocalization(provider);
	}
}
using System.Collections.Generic;
using DevExpress.Web.Resources;
using DevExpress.XtraReports.Web.Native.ClientControls;
using DevExpress.XtraReports.Web.Native.ClientControls.Services.NetCore;

namespace DevExpress.AspNetCore.Reporting.Native.Services;

public class WebResourcesService : DefaultWebResourcesService
{
	public override string GetCldrDataJson(string cultureName, string twoLetterISOLanguageName)
	{
		return CldrDataUtils.GetCldrDataJson(cultureName, twoLetterISOLanguageName);
	}

	public override string GetSupplementalJson()
	{
		return CldrDataUtils.GetSupplementalJson();
	}

	protected override Dictionary<string, string> GetLocalizationCore(ILocalizationInfoProvider provider)
	{
		return LocalizationInitializer.GetLocalization(provider);
	}
}
using System.Collections.Generic;
using DevExpress.Web.Resources;
using DevExpress.XtraReports.Web.Native.ClientControls;
using DevExpress.XtraReports.Web.Native.ClientControls.Services.NetCore;

namespace DevExpress.AspNetCore.Reporting.Native.Services;

public class WebResourcesService : DefaultWebResourcesService
{
	public override string GetCldrDataJson(string cultureName, string twoLetterISOLanguageName)
	{
		return CldrDataUtils.GetCldrDataJson(cultureName, twoLetterISOLanguageName);
	}

	public override string GetSupplementalJson()
	{
		return CldrDataUtils.GetSupplementalJson();
	}

	protected override Dictionary<string, string> GetLocalizationCore(ILocalizationInfoProvider provider)
	{
		return LocalizationInitializer.GetLocalization(provider);
	}
}
using System.Collections.Generic;
using DevExpress.Web.Resources;
using DevExpress.XtraReports.Web.Native.ClientControls;
using DevExpress.XtraReports.Web.Native.ClientControls.Services.NetCore;

namespace DevExpress.AspNetCore.Reporting.Native.Services;

public class WebResourcesService : DefaultWebResourcesService
{
	public override string GetCldrDataJson(string cultureName, string twoLetterISOLanguageName)
	{
		return CldrDataUtils.GetCldrDataJson(cultureName, twoLetterISOLanguageName);
	}

	public override string GetSupplementalJson()
	{
		return CldrDataUtils.GetSupplementalJson();
	}

	protected override Dictionary<string, string> GetLocalizationCore(ILocalizationInfoProvider provider)
	{
		return LocalizationInitializer.GetLocalization(provider);
	}
}
using System;
using DevExpress.AspNetCore.Reporting.ParametersPanel.Native;
using DevExpress.AspNetCore.Reporting.WebDocumentViewer;
using DevExpress.XtraPrinting.Native;
using DevExpress.XtraPrinting.Native.Extensions;
using DevExpress.XtraReports.Web.ParametersPanel;
using DevExpress.XtraReports.Web.ParametersPanel.Native;
using DevExpress.XtraReports.Web.WebDocumentViewer.Native;
using DevExpress.XtraReports.Web.WebDocumentViewer.Native.Services;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace DevExpress.AspNetCore.Reporting.ParametersPanel;

public class ReportParametersPanelBuilder : WebDocumentViewerBuilderBase<ParametersPanelSettings, ReportParametersPanelBuilder, ReportParametersPanelModel>
{
	private readonly IParametersPanelModelGenerator modelGenerator;

	protected override string DefaultComponentName => "ParametersPanel";

	private ReportParametersPanelClientSideEventsBuilder ClientSideEventsBuilder { get; set; }

	protected override ParametersPanelSettings Settings { get; } = new ParametersPanelSettings();

	protected override string ClientSideClassName => "DevExpress.Reporting.Viewer.DxReportParametersPanel";

	protected override string SkeletonClassName => null;

	public ReportParametersPanelBuilder ClientSideEvents(Action<ReportParametersPanelClientSideEventsBuilder> configure)
	{
		configure(ClientSideEventsBuilder);
		return this;
	}

	protected override ParametersPanelClientSideModel GenerateClientSideModel()
	{
		ReportParametersPanelModel reportParametersPanelModel = Model;
		if (reportParametersPanelModel == null)
		{
			IReportModelInfo reportModelInfo = GetReportModelInfo();
			reportParametersPanelModel = modelGenerator.GenerateAsync(reportModelInfo).Await();
			reportParametersPanelModel.RightToLeft = Settings.RightToLeft;
			reportParametersPanelModel.AccessibilityCompliant = Settings.AccessibilityCompliant;
			reportParametersPanelModel.HandlerUri = Settings.HandlerUri;
		}
		return new ParametersPanelClientSideModel(reportParametersPanelModel)
		{
			ClientSideEvents = Settings.ClientSideEvents
		};
	}

	public ReportParametersPanelBuilder(IHtmlHelper htmlHelper)
		: this(htmlHelper, null)
	{
	}

	public ReportParametersPanelBuilder(IHtmlHelper htmlHelper, string name)
		: base(htmlHelper, name)
	{
		modelGenerator = ServiceProvider.GetService<IParametersPanelModelGenerator>();
		ClientSideEventsBuilder = new ReportParametersPanelClientSideEventsBuilder(Settings.ClientSideEvents);
	}
}using DevExpress.AspNetCore.Reporting.ParametersPanel.Native.DataContracts;
using DevExpress.AspNetCore.Reporting.WebDocumentViewer;

namespace DevExpress.AspNetCore.Reporting.ParametersPanel;

public class ReportParametersPanelClientSideEventsBuilder : WebDocumentViewerClientSideEventsBuilderBase<ReportParametersPanelClientSideEventsBuilder, ParametersPanelClientSideEvents>
{
	public ReportParametersPanelClientSideEventsBuilder()
		: base(new ParametersPanelClientSideEvents("assignGlobal"))
	{
	}

	internal ReportParametersPanelClientSideEventsBuilder(ParametersPanelClientSideEvents events)
		: base(events)
	{
	}
}

