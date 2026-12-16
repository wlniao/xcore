namespace Wlniao
{
    /// <summary>
    /// 数据库链接信息
    /// </summary>
    public abstract class DbConnectInfo
    {
        private static string _connstrRw = null;  //读写链接
        private static string _connstrRo = null;  //只读链接
		private static string _connstrType = null;
		private static string _connstrPgsql = null;
		private static string _connstrMysql = null;
		private static string _connstrSqlite = null;
        private static string _connstrSqlsqlver = null;
		/// <summary>
		/// 数据库连接字符串
		/// </summary>
		public static string WLN_CONNSTR
		{
			get
			{
				_connstrRw ??= Wlniao.Config.GetConfigs("WLN_CONNSTR");

				if (!string.IsNullOrEmpty(_connstrRw))
				{
					return _connstrRw;
				}
				_connstrRw = WLN_CONNSTR_TYPE switch
				{
					"mysql" => WLN_CONNSTR_MYSQL,
					"pgsql" or "postgresql" => WLN_CONNSTR_PGSQL,
					_ => WLN_CONNSTR_SQLITE
				};
				return _connstrRw;
			}
		}
		/// <summary>
		/// 数据库连接类型 默认：sqlite/mysql/pgsql
		/// </summary>
		public static string WLN_CONNSTR_TYPE
		{
            get
            {
	            if (!string.IsNullOrEmpty(_connstrType))
	            {
		            return _connstrType;
	            }
	            _connstrType = Wlniao.Config.GetConfigs("WLN_CONNSTR_TYPE");
	            if (!string.IsNullOrEmpty(_connstrType))
	            {
		            return _connstrType;
	            }
	            if (!string.IsNullOrEmpty(WLN_CONNSTR_MYSQL))
	            {
	                _connstrType = "mysql";
	            }
	            else if (!string.IsNullOrEmpty(WLN_CONNSTR_PGSQL))
	            {
	                _connstrType = "pgsql";
	            }
	            else if (!string.IsNullOrEmpty(WLN_CONNSTR_SQLSERVER))
	            {
	                _connstrType = "sqlserver";
	            }
                else
                {
	                _connstrType = "sqlite";
                }
                return _connstrType;
            }
		}
		/// <summary>
		/// 连接的数据库服务器地址（默认为127.0.0.1）
		/// </summary>
		public static string WLN_CONNSTR_HOST => Wlniao.Config.GetSetting("WLN_CONNSTR_HOST", "127.0.0.1");

		/// <summary>
		/// 连接的数据库名称
		/// </summary>
		public static string WLN_CONNSTR_NAME => Wlniao.Config.GetSetting("WLN_CONNSTR_NAME");
        /// <summary>
        /// 连接数据库的用户账号
        /// </summary>
        public static string WLN_CONNSTR_UID => Wlniao.Config.GetEncrypt("WLN_CONNSTR_UID", Config.Secret);

        /// <summary>
        /// 连接数据库的用户密码
        /// </summary>
        public static string WLN_CONNSTR_PWD => Wlniao.Config.GetEncrypt("WLN_CONNSTR_PWD", Config.Secret);

        /// <summary>
        /// MySql数据库连接字符串
        /// </summary>
        public static string WLN_CONNSTR_READONLY
        {
            get
            {
                _connstrRo ??= Wlniao.Config.GetConfigs("WLN_CONNSTR_READONLY");
                if (string.IsNullOrEmpty(_connstrRo))
                {
                    _connstrRo = WLN_CONNSTR;
                }
                return _connstrRo;
            }
        }
        /// <summary>
        /// PostgreSQL数据库连接字符串
        /// </summary>
        public static string WLN_CONNSTR_PGSQL
        {
            get
            {
                if (_connstrPgsql != null) return _connstrPgsql;
                _connstrPgsql = Wlniao.Config.GetConfigs("WLN_CONNSTR_PGSQL");
                if (!string.IsNullOrEmpty(_connstrPgsql)) return _connstrPgsql;
                var pgsqlSsl = Wlniao.Config.GetConfigs("PGSQL_SSL", "prefer");
                var pgsqlPort = Wlniao.Config.GetConfigs("PGSQL_PORT", "5432");
                var pgsqlHost = Wlniao.Config.GetConfigs("PGSQL_HOST", WLN_CONNSTR_HOST);
                var pgsqlName = Wlniao.Config.GetConfigs("PGSQL_NAME", WLN_CONNSTR_NAME);
                var pgsqlUid = Wlniao.Config.GetEncrypt("PGSQL_UID", Config.Secret, WLN_CONNSTR_UID);
                var pgsqlPwd = Wlniao.Config.GetEncrypt("PGSQL_PWD", Config.Secret, WLN_CONNSTR_PWD);
                if (!string.IsNullOrEmpty(pgsqlHost) && !string.IsNullOrEmpty(pgsqlUid) && !string.IsNullOrEmpty(pgsqlPwd))
                {
                    _connstrPgsql = $"Host={pgsqlHost};Port={pgsqlPort};Database={pgsqlName};Username={pgsqlUid};Password={pgsqlPwd};Encoding=UTF8;SSL Mode={pgsqlSsl};";
                }
                return _connstrPgsql;
            }
        }

        /// <summary>
        /// MySql数据库连接字符串
        /// </summary>
        public static string WLN_CONNSTR_MYSQL
        {
            get
            {
	            if (_connstrMysql != null) return _connstrMysql;
	            _connstrMysql = Wlniao.Config.GetConfigs("WLN_CONNSTR_MYSQL");
	            if (!string.IsNullOrEmpty(_connstrMysql)) return _connstrMysql;
	            var mysqlSsl = Wlniao.Config.GetConfigs("MYSQL_SSL", "none");
                var mysqlPort = Wlniao.Config.GetConfigs("MYSQL_PORT", "3306");
                var mysqlHost = Wlniao.Config.GetConfigs("MYSQL_HOST", WLN_CONNSTR_HOST);
                var mysqlName = Wlniao.Config.GetConfigs("MYSQL_NAME", WLN_CONNSTR_NAME);
                var mysqlUid = Wlniao.Config.GetEncrypt("MYSQL_UID", Config.Secret, WLN_CONNSTR_UID);
                var mysqlPwd = Wlniao.Config.GetEncrypt("MYSQL_PWD", Config.Secret, WLN_CONNSTR_PWD);
                if (!string.IsNullOrEmpty(mysqlHost) && !string.IsNullOrEmpty(mysqlUid) && !string.IsNullOrEmpty(mysqlPwd))
                {
	                _connstrMysql = $"Server={mysqlHost};Port={mysqlPort};Database={mysqlName};Uid={mysqlUid};Pwd={mysqlPwd};CharSet=utf8;SslMode={mysqlSsl};";
                }
                return _connstrMysql;
            }
        }

		/// <summary>
		/// Sqlite数据库连接字符串
		/// </summary>
		public static string WLN_CONNSTR_SQLITE
		{
			get
			{
				if (_connstrSqlite != null) return _connstrSqlite;
				var connStr = Wlniao.Config.GetConfigs("WLN_CONNSTR_SQLITE");
				if (string.IsNullOrEmpty(connStr))
				{
                    var file = Wlniao.IO.PathTool.Map(Wlniao.Config.GetSetting("SQLITE_FILE", $"{XCore.FrameworkRoot}/sqlite.db"));
					var folder = System.IO.Path.GetDirectoryName(file);
					if (!string.IsNullOrEmpty(folder) && (folder.LastIndexOf('/') > 0 || folder.LastIndexOf('\\') > 0) && !System.IO.Directory.Exists(folder))
					{
						// 数据库文件所在目录不存在时自动创建目录
						System.IO.Directory.CreateDirectory(folder);
					}
					_connstrSqlite = "Data Source=" + file;
				}
				else if(connStr.IndexOf('=') < 0)
				{
					var file = Wlniao.IO.PathTool.Map(connStr);
					var folder = System.IO.Path.GetDirectoryName(file);
					if (!string.IsNullOrEmpty(folder) && (folder.LastIndexOf('/') > 0 || folder.LastIndexOf('\\') > 0) && !System.IO.Directory.Exists(folder))
					{
						// 数据库文件所在目录不存在时自动创建目录
						System.IO.Directory.CreateDirectory(folder);
					}
					_connstrSqlite = "Data Source=" + file;
				}
				else
				{
					_connstrSqlite = connStr;
				}

				return _connstrSqlite;
			}
		}

		/// <summary>
		/// SqlServer数据库连接字符串
		/// </summary>
		public static string WLN_CONNSTR_SQLSERVER
        {
            get
            {
	            if (_connstrSqlsqlver != null) return _connstrSqlsqlver;
	            _connstrSqlsqlver = Wlniao.Config.GetConfigs("WLN_CONNSTR_SQLSERVER");
	            if (!string.IsNullOrEmpty(_connstrSqlsqlver)) return _connstrSqlsqlver;
	            var mssqlHost = Wlniao.Config.GetConfigs("MSSQL_HOST", WLN_CONNSTR_HOST);
                var mssqlName = Wlniao.Config.GetConfigs("MSSQL_NAME", WLN_CONNSTR_NAME);
                var mssqlUid = Wlniao.Config.GetEncrypt("MSSQL_UID", Config.Secret, WLN_CONNSTR_UID);
                var mssqlPwd = Wlniao.Config.GetEncrypt("MSSQL_PWD", Config.Secret, WLN_CONNSTR_PWD);
                if (string.IsNullOrEmpty(mssqlName) || string.IsNullOrEmpty(mssqlUid) || string.IsNullOrEmpty(mssqlPwd))
                {
	                _connstrSqlsqlver = "";
	                return _connstrSqlsqlver;
                }
                var wlnMssqlPort = Wlniao.Config.GetConfigs("MSSQL_PORT", "1433");
                _connstrSqlsqlver = $"Server={mssqlHost},{wlnMssqlPort};Database={mssqlName};User Id={mssqlUid};Password={mssqlPwd};TrustServerCertificate=true;";
                return _connstrSqlsqlver;
            }
        }

    }
}