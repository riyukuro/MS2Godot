// names in the game's tables are Korean too, which the old code pages of a Windows console can not show
try { Console.OutputEncoding = new System.Text.UTF8Encoding(false); }
catch (IOException) { }
return ServerData.Tool.Run(args, Console.Out);
