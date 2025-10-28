using System.Globalization;
using System.Xml.Linq;

namespace AttemptDeleter
{
    internal class Program
    {
        record struct Times
        {
            public TimeSpan RealTime;
            public TimeSpan GameTime;
        }

        static void PrintUsage()
        {
            Console.Error.WriteLine("Usage: AttemptDeleter.exe [--forceRebuild] <input> <id> [output]");
            Environment.Exit(1);
        }

        static int Main(string[] args)
        {
            if (args.Length < 2)
            {
                PrintUsage();
            }

            try
            {
                bool forceRebuild = false;

                // Parse switches.

                int i = 0;
                while (i < args.Length && args[i].StartsWith("--"))
                {
                    switch (args[i][2..])
                    {
                        case "forceRebuild":
                            forceRebuild = true;
                            break;

                        default:
                            Console.Error.WriteLine("Unknown switch: {0}", args[i]);
                            return 1;
                    }

                    i++;
                }

                if (args.Length - i < 2)
                {
                    PrintUsage();
                }

                string filename = args[i];
                string badRun = args[i + 1];
                string outFile = args.Length - i > 2 ? args[i + 2] : filename;
                XElement run = XElement.Load(filename);
                XElement attemptHistory = run.Element("AttemptHistory")!;
                bool useGameTime = false;
                string pb = string.Empty;
                TimeSpan shortestTime = TimeSpan.MaxValue;
                XElement? badAttempt = null;
                TimeSpan badAttemptTime = TimeSpan.MaxValue;

                foreach (XElement attempt in attemptHistory.Elements("Attempt"))
                {
                    // Autodetect the use of game time.

                    if (attempt.Element("GameTime") is not null)
                    {
                        useGameTime = true;
                    }

                    // Every attempt should have an ID, otherwise the splits file is malformed.

                    string id = (string)attempt.Attribute("id")!;

                    if (id == badRun)
                    {
                        badAttempt = attempt;
                        XElement? badAttemptTimeElem = attempt.Element(useGameTime ? "GameTime" : "RealTime");
                        
                        if (badAttemptTimeElem is null)
                        {
                            continue;
                        }

                        badAttemptTime = TimeSpan.ParseExact(badAttemptTimeElem.Value, "c", CultureInfo.InvariantCulture);
                        continue;
                    }

                    // Figure out which run is the actual PB.

                    XElement? attemptTimeElem = attempt.Element(useGameTime ? "GameTime" : "RealTime");

                    if (attemptTimeElem is null)
                    {
                        // This attempt didn't reach the end of the game.
                        continue;
                    }

                    TimeSpan attemptTime = TimeSpan.ParseExact(attemptTimeElem.Value, "c", CultureInfo.InvariantCulture);

                    if (attemptTime < shortestTime)
                    {
                        shortestTime = attemptTime;
                        pb = id;
                    }
                }

                if (string.IsNullOrEmpty(pb))
                {
                    Console.Error.WriteLine("You have to finish at least one run aside from the bad run.");
                    return 1;
                }

                if (badAttempt is null)
                {
                    Console.Error.WriteLine("The splits file does not contain a run with id {0}", badRun);
                    return 1;
                }

                badAttempt.Remove();
                bool rebuildPb = forceRebuild || badAttemptTime < shortestTime;

                if (rebuildPb)
                {
                    Console.WriteLine("Rebuilding PB from attempt {0} ({1})", pb, shortestTime);
                }

                // Rebuild the run.

                XElement segs = run.Element("Segments")!;

                Times runTimes = new()
                {
                    RealTime = TimeSpan.Zero,
                    GameTime = TimeSpan.Zero
                };

                foreach (XElement seg in segs.Elements("Segment"))
                {
                    XElement splitTime = seg.Element("SplitTimes")?.Elements("SplitTime")
                        .Single(st => (string)st.Attribute("name")! == "Personal Best")!;

                    XElement history = seg.Element("SegmentHistory")!;

                    // Remove the bad segment.

                    history.Elements("Time")
                        .SingleOrDefault(time => (string)time.Attribute("id")! == badRun)?.Remove();

                    if (rebuildPb)
                    {
                        XElement? pbTime = history.Elements("Time").SingleOrDefault(time => (string)time.Attribute("id")! == pb);
                        Times timesNew = new();

                        if (pbTime is null)
                        {
                            // The split was skipped in pb.

                            string name = seg.Element("Name")!.Value;
                            Console.Write("{0} was skipped in PB. Enter a real time for this segment: ", name);
                            XElement segTimeNew = new("Time");
                            segTimeNew.SetAttributeValue("id", pb);
                            timesNew.RealTime = TimeSpan.ParseExact(Console.ReadLine()!, "c", CultureInfo.InvariantCulture);
                            segTimeNew.Add(new XElement("RealTime", timesNew.RealTime.ToString("c", CultureInfo.InvariantCulture)));

                            if (useGameTime)
                            {
                                Console.Write("Enter a game time for this segment: ");
                                timesNew.GameTime = TimeSpan.ParseExact(Console.ReadLine()!, "c", CultureInfo.InvariantCulture);
                                segTimeNew.Add(new XElement("GameTime", timesNew.GameTime.ToString("c", CultureInfo.InvariantCulture)));
                            }

                            history.Add(segTimeNew);
                        }
                        else
                        {
                            timesNew.RealTime = TimeSpan.ParseExact(pbTime.Element("RealTime")!.Value, "c", CultureInfo.InvariantCulture);

                            if (useGameTime)
                            {
                                timesNew.GameTime = TimeSpan.ParseExact(pbTime.Element("GameTime")!.Value, "c", CultureInfo.InvariantCulture);
                            }
                        }

                        runTimes.RealTime += timesNew.RealTime;
                        splitTime.SetElementValue("RealTime", runTimes.RealTime.ToString("c", CultureInfo.InvariantCulture));

                        if (useGameTime)
                        {
                            runTimes.GameTime += timesNew.GameTime;
                            splitTime.SetElementValue("GameTime", runTimes.GameTime.ToString("c", CultureInfo.InvariantCulture));
                        }
                    }
                }
                
                run.Save(outFile);
                Console.WriteLine("Successfully deleted run {0} and saved splits to {1}.", badRun, outFile);
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e.Message);
                return 1;
            }
        }
    }
}
