using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Xml;
using System.Xml.Linq;

namespace Liubai
{
    internal sealed class LongGoal
    {
        public const int TitleLimit = 100;

        public LongGoal(Guid id, string title, DateTime start, DateTime end)
        {
            Id = id;
            Title = title;
            Start = start.Date;
            End = end.Date;
        }

        public Guid Id { get; private set; }
        public string Title { get; private set; }
        public DateTime Start { get; private set; }
        public DateTime End { get; private set; }
        public string Period
        {
            get { return Start.ToString("yyyy.MM.dd") + " 至 " + End.ToString("yyyy.MM.dd"); }
        }

        public bool Includes(DateTime date)
        {
            return Start <= date.Date && date.Date <= End;
        }
    }

    internal sealed class LongGoalStore
    {
        private readonly string path;
        private const string DateFormat = "yyyy-MM-dd";

        public LongGoalStore(string path)
        {
            this.path = path;
        }

        public List<LongGoal> Read()
        {
            var goals = new List<LongGoal>();
            try
            {
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = XmlReader.Create(file, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit }))
                {
                    var root = XElement.Load(reader);
                    if (root.Name != "goals") throw new InvalidDataException();
                    var ids = new HashSet<Guid>();
                    foreach (var row in root.Elements())
                    {
                        Guid id;
                        DateTime start, end;
                        string title = row.Value;
                        if (row.Name != "goal" ||
                            !Guid.TryParseExact((string)row.Attribute("id"), "D", out id) || !ids.Add(id) ||
                            !TryDate(row, "start", out start) || !TryDate(row, "end", out end) ||
                            start > end || String.IsNullOrWhiteSpace(title) || title.Length > LongGoal.TitleLimit)
                            throw new InvalidDataException();
                        goals.Add(new LongGoal(id, title, start, end));
                    }
                }
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            goals.Sort(delegate(LongGoal first, LongGoal second) {
                int result = first.Start.CompareTo(second.Start);
                return result != 0 ? result : String.Compare(first.Title, second.Title, StringComparison.CurrentCulture);
            });
            return goals;
        }

        private static bool TryDate(XElement row, string name, out DateTime date)
        {
            return DateTime.TryParseExact((string)row.Attribute(name), DateFormat, CultureInfo.InvariantCulture,
                                          DateTimeStyles.None, out date);
        }

        public List<LongGoal> Update(Guid id, LongGoal replacement)
        {
            using (var mutex = new Mutex(false, @"Local\Shimu.LongGoals"))
            {
                bool locked;
                try { locked = mutex.WaitOne(TimeSpan.FromSeconds(2)); }
                catch (AbandonedMutexException) { locked = true; }
                if (!locked) throw new IOException();

                try
                {
                    var goals = Read();
                    goals.RemoveAll(item => item.Id == id);
                    if (replacement != null) goals.Add(replacement);

                    var root = new XElement("goals");
                    foreach (var item in goals)
                        root.Add(new XElement("goal",
                            new XAttribute("id", item.Id.ToString("D")),
                            new XAttribute("start", item.Start.ToString(DateFormat, CultureInfo.InvariantCulture)),
                            new XAttribute("end", item.End.ToString(DateFormat, CultureInfo.InvariantCulture)),
                            item.Title));
                    if (!PreferenceFile.Write(path, root.ToString()))
                        throw new IOException();
                    return Read();
                }
                finally { mutex.ReleaseMutex(); }
            }
        }
    }
}
