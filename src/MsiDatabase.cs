using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace QwertyFr.Installer
{
    /// <summary>File to store in a binary column.</summary>
    public sealed class MsiStream
    {
        public readonly string Path;

        public MsiStream(string path)
        {
            Path = path;
        }
    }

    /// <summary>
    /// Schema of a table. Columns are written "Name:type" with the types of the Windows
    /// Installer documentation: s72 is a string of 72 characters, l a localizable one, i2 and
    /// i4 are integers, v0 is binary data, and an upper-case letter makes the column nullable.
    /// </summary>
    public sealed class MsiTable
    {
        public readonly string Name;
        private readonly int keyCount;
        private readonly string[][] columns;

        public MsiTable(string name, int keyCount, params string[] columns)
        {
            Name = name;
            this.keyCount = keyCount;
            this.columns = columns.Select(column => column.Split(':')).ToArray();
        }

        public string CreateStatement
        {
            get
            {
                return "CREATE TABLE `" + Name + "` (" +
                    string.Join(", ", columns.Select(column => "`" + column[0] + "` " + SqlType(column[1]))) +
                    " PRIMARY KEY " + string.Join(", ", columns.Take(keyCount).Select(column => "`" + column[0] + "`")) + ")";
            }
        }

        public string InsertStatement
        {
            get
            {
                return "INSERT INTO `" + Name + "` (" + string.Join(", ", columns.Select(column => "`" + column[0] + "`")) +
                    ") VALUES (" + string.Join(", ", columns.Select(column => "?")) + ")";
            }
        }

        private static string SqlType(string type)
        {
            char kind = char.ToLowerInvariant(type[0]);
            string size = type.Substring(1);
            string sql;
            switch (kind)
            {
                case 's':
                case 'l':
                    sql = size == "0" ? "LONGCHAR" : "CHAR(" + size + ")";
                    break;
                case 'i':
                    sql = size == "2" ? "SHORT" : "LONG";
                    break;
                case 'v':
                    sql = "OBJECT";
                    break;
                default:
                    throw new ArgumentException("Unknown column type " + type);
            }
            return sql + (char.IsLower(type[0]) ? " NOT NULL" : "") + (kind == 'l' ? " LOCALIZABLE" : "");
        }
    }

    /// <summary>Windows Installer database, through the msi.dll of Windows.</summary>
    public sealed class MsiDatabase : IDisposable
    {
        private const int NoMoreItems = 259;
        private const int MoreData = 234;
        private const int MaximumSummaryProperties = 20;
        private const int NullInteger = int.MinValue;
        private static readonly IntPtr ReadOnlyMode = IntPtr.Zero;
        private static readonly IntPtr CreateMode = new IntPtr(3);

        private readonly uint database;

        private MsiDatabase(string path, IntPtr mode)
        {
            Check(NativeMethods.MsiOpenDatabase(path, mode, out database), path);
        }

        public static MsiDatabase Create(string path)
        {
            return new MsiDatabase(path, CreateMode);
        }

        public static MsiDatabase OpenRead(string path)
        {
            return new MsiDatabase(path, ReadOnlyMode);
        }

        /// <summary>Runs a query, replacing its question marks with the values.</summary>
        public void Execute(string query, params object[] values)
        {
            Run(query, values, delegate { });
        }

        public void Insert(MsiTable table, params object[] values)
        {
            Execute(table.InsertStatement, values);
        }

        public List<string[]> Query(string query)
        {
            List<string[]> rows = new List<string[]>();
            Run(query, new object[0], delegate(uint view)
            {
                while (true)
                {
                    uint record;
                    int status = NativeMethods.MsiViewFetch(view, out record);
                    if (status == NoMoreItems)
                    {
                        return;
                    }
                    Check(status, query);
                    using (new Handle(record))
                    {
                        int count = NativeMethods.MsiRecordGetFieldCount(record);
                        rows.Add(Enumerable.Range(1, count).Select(field => ReadField(record, field)).ToArray());
                    }
                }
            });
            return rows;
        }

        /// <summary>Sets summary properties, given by their documented numbers (PID_*).</summary>
        public void SetSummary(IDictionary<int, object> properties)
        {
            const uint Int16Type = 2, Int32Type = 3, StringType = 30;
            const int CodePage = 1;
            uint summary;
            Check(NativeMethods.MsiGetSummaryInformation(database, null, MaximumSummaryProperties, out summary), "summary");
            using (new Handle(summary))
            {
                foreach (KeyValuePair<int, object> property in properties)
                {
                    string text = property.Value as string;
                    uint type = text != null ? StringType : property.Key == CodePage ? Int16Type : Int32Type;
                    int number = text != null ? 0 : (int)property.Value;
                    Check(NativeMethods.MsiSummaryInfoSetProperty(summary, property.Key, type, number, IntPtr.Zero, text), "summary");
                }
                Check(NativeMethods.MsiSummaryInfoPersist(summary), "summary");
            }
        }

        public void Commit()
        {
            Check(NativeMethods.MsiDatabaseCommit(database), "commit");
        }

        public void Dispose()
        {
            NativeMethods.MsiCloseHandle(database);
        }

        private void Run(string query, object[] values, Action<uint> read)
        {
            uint view;
            Check(NativeMethods.MsiDatabaseOpenView(database, query, out view), query);
            using (new Handle(view))
            {
                uint record = values.Length == 0 ? 0 : NativeMethods.MsiCreateRecord((uint)values.Length);
                using (new Handle(record))
                {
                    for (int index = 0; index < values.Length; index++)
                    {
                        Check(SetField(record, (uint)index + 1, values[index]), query);
                    }
                    Check(NativeMethods.MsiViewExecute(view, record), query + " [" + string.Join(", ", values) + "]");
                    read(view);
                }
            }
        }

        private static int SetField(uint record, uint field, object value)
        {
            MsiStream stream = value as MsiStream;
            if (stream != null)
            {
                return NativeMethods.MsiRecordSetStream(record, field, stream.Path);
            }
            return value is int
                ? NativeMethods.MsiRecordSetInteger(record, field, (int)value)
                : NativeMethods.MsiRecordSetString(record, field, (string)value);
        }

        private static string ReadField(uint record, int field)
        {
            int number = NativeMethods.MsiRecordGetInteger(record, (uint)field);
            if (number != NullInteger)
            {
                return number.ToString();
            }
            int length = 0;
            int status = NativeMethods.MsiRecordGetString(record, (uint)field, new StringBuilder(1), ref length);
            if (status != 0 && status != MoreData)
            {
                return "(binary)";
            }
            StringBuilder text = new StringBuilder(++length);
            Check(NativeMethods.MsiRecordGetString(record, (uint)field, text, ref length), "field");
            return text.ToString();
        }

        private static void Check(int status, string action)
        {
            if (status != 0)
            {
                throw new InvalidOperationException(action + ": " + new Win32Exception(status).Message + " (" + status + ")");
            }
        }

        private struct Handle : IDisposable
        {
            private readonly uint value;

            public Handle(uint value)
            {
                this.value = value;
            }

            public void Dispose()
            {
                if (value != 0)
                {
                    NativeMethods.MsiCloseHandle(value);
                }
            }
        }

        private static class NativeMethods
        {
            [DllImport("msi.dll", CharSet = CharSet.Unicode)]
            public static extern int MsiOpenDatabase(string path, IntPtr mode, out uint database);
            [DllImport("msi.dll", CharSet = CharSet.Unicode)]
            public static extern int MsiDatabaseOpenView(uint database, string query, out uint view);
            [DllImport("msi.dll")]
            public static extern int MsiDatabaseCommit(uint database);
            [DllImport("msi.dll")]
            public static extern int MsiViewExecute(uint view, uint record);
            [DllImport("msi.dll")]
            public static extern int MsiViewFetch(uint view, out uint record);
            [DllImport("msi.dll")]
            public static extern int MsiCloseHandle(uint handle);
            [DllImport("msi.dll")]
            public static extern uint MsiCreateRecord(uint fields);
            [DllImport("msi.dll")]
            public static extern int MsiRecordGetFieldCount(uint record);
            [DllImport("msi.dll")]
            public static extern int MsiRecordGetInteger(uint record, uint field);
            [DllImport("msi.dll", CharSet = CharSet.Unicode)]
            public static extern int MsiRecordGetString(uint record, uint field, StringBuilder value, ref int length);
            [DllImport("msi.dll")]
            public static extern int MsiRecordSetInteger(uint record, uint field, int value);
            [DllImport("msi.dll", CharSet = CharSet.Unicode)]
            public static extern int MsiRecordSetString(uint record, uint field, string value);
            [DllImport("msi.dll", CharSet = CharSet.Unicode)]
            public static extern int MsiRecordSetStream(uint record, uint field, string path);
            [DllImport("msi.dll", CharSet = CharSet.Unicode)]
            public static extern int MsiGetSummaryInformation(uint database, string path, uint updates, out uint summary);
            [DllImport("msi.dll", CharSet = CharSet.Unicode)]
            public static extern int MsiSummaryInfoSetProperty(
                uint summary, int property, uint type, int number, IntPtr time, string text);
            [DllImport("msi.dll")]
            public static extern int MsiSummaryInfoPersist(uint summary);
        }
    }
}
