using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;
using PKVault.Core.Cobblemon;

int checks=0;
void Check(bool success,string label){if(!success)throw new Exception(label);checks++;Console.WriteLine("PASS "+label);}
var player=Guid.NewGuid();var pokemon=Guid.NewGuid();
using var raw=new MemoryStream();
void U16(int value){Span<byte>b=stackalloc byte[2];BinaryPrimitives.WriteUInt16BigEndian(b,(ushort)value);raw.Write(b);}
void I32(int value){Span<byte>b=stackalloc byte[4];BinaryPrimitives.WriteInt32BigEndian(b,value);raw.Write(b);}
void String(string value){var b=Encoding.UTF8.GetBytes(value);U16(b.Length);raw.Write(b);}
void Tag(int type,string name){raw.WriteByte((byte)type);String(name);}
Tag(10,"");
Tag(2,"BoxCount");U16(2);
Tag(10,"Box0");
Tag(8,"BoxName");String("First");
Tag(10,"Slot0");
Tag(11,"UUID");I32(4);raw.Write(pokemon.ToByteArray(bigEndian:true));
Tag(8,"Species");String("addon:unknown_mon");
Tag(8,"FormId");String("custom_form");
Tag(3,"Level");I32(42);
Tag(1,"Shiny");raw.WriteByte(1);
Tag(10,"AddonOpaque");Tag(7,"Bytes");I32(5);raw.Write(new byte[]{0,255,128,1,7});raw.WriteByte(0);
raw.WriteByte(0);
raw.WriteByte(0);
Tag(10,"Box1");Tag(8,"BoxName");String("Second");raw.WriteByte(0);
raw.WriteByte(0);
var original=raw.ToArray();
var compressed=CobblemonOfflineMove.Compress(original);
var extracted=CobblemonOfflineMove.ExtractNbt(compressed,pokemon,0,0);
var restored=CobblemonOfflineMove.InsertNbt(extracted.Pc,extracted.Payload,pokemon,0,0);
Check(CobblemonOfflineMove.Decompress(restored).SequenceEqual(original),"exact raw NBT payload restored");
var moved=CobblemonOfflineMove.MoveNbt(original,pokemon,0,0,1,29);
var parsed=CobblemonWorldReader.ReadNative(CobblemonOfflineMove.Compress(moved),".dat");
Check(parsed["Box0"]!["Slot0"]==null&&parsed["Box1"]!["Slot29"]!["Species"]!.GetValue<string>()=="addon:unknown_mon","cross-box move");
Check(parsed["Box1"]!["Slot29"]!["AddonOpaque"]!["Bytes"]!.AsArray()[1]!.GetValue<int>()==-1,"unknown addon bytes retained");
try{CobblemonOfflineMove.MoveNbt(original,Guid.NewGuid(),0,0,1,29);throw new Exception("wrong UUID accepted");}catch(InvalidOperationException){Check(true,"wrong UUID rejected");}
try{CobblemonOfflineMove.InsertNbt(compressed,extracted.Payload,pokemon,1,29);throw new Exception("duplicate UUID accepted");}catch(InvalidOperationException){Check(true,"duplicate UUID rejected");}
var temp=Path.Combine(Path.GetTempPath(),"pkvault-native-"+Guid.NewGuid().ToString("N"));
try
{
    var world=Path.Combine(temp,"world");var storage=Path.Combine(temp,"bank");var pcRoot=Path.Combine(world,"pokemon","pcstore");
    Directory.CreateDirectory(pcRoot);Directory.CreateDirectory(storage);
    File.WriteAllBytes(Path.Combine(world,"level.dat"),[1]);File.WriteAllBytes(Path.Combine(world,"session.lock"),new byte[3]);
    var empty=await CobblemonWorldReader.Read(world);
    Check(empty["boxes"]!.AsArray().Count==0&&empty["pcAvailable"]!.GetValue<bool>()==false,"empty world is accessible before PC creation");
    var initialPartyRoot=Path.Combine(world,"pokemon","playerpartystore");Directory.CreateDirectory(initialPartyRoot);
    var initialParty=Path.Combine(initialPartyRoot,player+".json");
    File.WriteAllText(initialParty,new JsonObject{["SlotCount"]=6,["Slot2"]=new JsonObject{["UUID"]=pokemon.ToString(),["Species"]="addon:unknown_mon",["Level"]=42,["Shiny"]=true}}.ToJsonString(CobblemonJsonContext.Default.Options));
    var partyOnly=await CobblemonWorldReader.Read(world);
    var wire=JsonNode.Parse(CobblemonWorldReader.Serialize(partyOnly))!;
    Check(wire["party"]![0]!["level"]!.GetValue<int>()==42,"reflection-disabled snapshot JSON serialization");
    var legacyCache=Path.Combine(world,"pkvault");Directory.CreateDirectory(legacyCache);
    File.WriteAllText(Path.Combine(legacyCache,"snapshot.json"),"""{"schema":1,"boxes":[{"index":0,"name":null,"slots":[]}],"speciesRegistry":[],"icons":[]}""");
    var legacy=await CobblemonWorldReader.Read(world);
    Check(legacy["boxes"]!.AsArray().Count==1&&legacy["party"]!.AsArray().Count==1,"legacy bridge snapshot and native party combine");
    var levelPath=await CobblemonWorldReader.Read(Path.Combine(world,"level.dat"));
    Check(levelPath["party"]!.AsArray().Count==1,"level.dat resolves to world root");
    Directory.Delete(legacyCache,true);
    Check(partyOnly["boxes"]!.AsArray().Count==0&&partyOnly["party"]!.AsArray()[0]!["index"]!.GetValue<int>()==2&&partyOnly["playerId"]!.GetValue<string>()==player.ToString(),"party visible without PC data");
    await CobblemonOfflineBank.Transfer(world,storage,player,pokemon,"DEPOSIT",-1,2,"42",7);
    var emptyParty=await CobblemonWorldReader.Read(world);await CobblemonOfflineBank.Attach(emptyParty,world,storage);
    Check(emptyParty["party"]!.AsArray().Count==0&&emptyParty["nativeBank"]!.AsArray().Count==1,"party deposit without PC file");
    await CobblemonOfflineBank.Transfer(world,storage,player,pokemon,"WITHDRAW",-1,2);
    Check((await CobblemonWorldReader.Read(world))["party"]!.AsArray().Count==1,"party-only withdrawal preserves record");
    var configRoot=Path.Combine(temp,"config","cobblemon");Directory.CreateDirectory(configRoot);
    File.WriteAllText(Path.Combine(configRoot,"main.json"),"""{"defaultBoxCount":100,"storageFormat":"nbt"}""");
    // The fixture world is directly under temp, so use the real saves layout
    // for initialization tests.
    var instance=Path.Combine(temp,"instance");var newWorld=Path.Combine(instance,"saves","fresh");
    var newPartyDir=Path.Combine(newWorld,"pokemon","playerpartystore",player.ToString("D")[..2]);Directory.CreateDirectory(newPartyDir);
    File.Copy(initialParty,Path.Combine(newPartyDir,player+".json"));
    File.WriteAllBytes(Path.Combine(newWorld,"level.dat"),[1]);File.WriteAllBytes(Path.Combine(newWorld,"session.lock"),new byte[3]);
    var instanceConfig=Path.Combine(instance,"config","cobblemon");Directory.CreateDirectory(instanceConfig);
    File.WriteAllText(Path.Combine(instanceConfig,"main.json"),"""{"defaultBoxCount":100,"storageFormat":"nbt"}""");
    var created=await CobblemonOfflineMove.InitializePc(newWorld,player);
    Check(created!=null&&File.Exists(created)&&created.EndsWith(".dat"),"stock nested PC file created by desktop");
    var createdSnapshot=await CobblemonWorldReader.Read(newWorld);
    Check(createdSnapshot["boxes"]!.AsArray().Count==100&&createdSnapshot["pcAvailable"]!.GetValue<bool>(),"configured 100 empty boxes");
    var createdBytes=File.ReadAllBytes(created!);
    Check(await CobblemonOfflineMove.InitializePc(newWorld,player)==created&&File.ReadAllBytes(created!).SequenceEqual(createdBytes),"initialization never overwrites existing PC");
    var jsonPc=CobblemonWorldReader.ReadNative(CobblemonOfflineMove.EmptyPc(30,true),".json");
    Check(jsonPc["BoxCount"]!.GetValue<int>()==30&&jsonPc["Box29"]!["BoxWallpaper"]!=null&&jsonPc["BackupStore"] is JsonObject,"stock JSON initialization metadata");
    // Test the actual staged-action adapter against a real native save:
    // drag and undo cannot touch the bytes; only explicit commit can write.
    var editSession=new PKVault.Core.TestSession();
    var beforeStage=File.ReadAllBytes(initialParty);
    var stageSource=CobblemonEditSession.Source(await CobblemonWorldReader.Read(world),-1,2,pokemon);
    var pendingMove=new CobblemonEditSession.Change(world,player,pokemon,"DEPOSIT",-1,2,-1,2,"42",7,stageSource,()=>CobblemonOfflineBank.Transfer(world,storage,player,pokemon,"DEPOSIT",-1,2,"42",7));
    await CobblemonEditSession.Stage(editSession,pendingMove);
    Check(editSession.Actions.Count==1&&editSession.Actions[0].Payload.type==PKVault.Core.DataActionType.MOVE_PKM,"native drag registers regular PKVault move action");
    Check(File.ReadAllBytes(initialParty).SequenceEqual(beforeStage)&&(await CobblemonOfflineBank.SharedSlots(storage)).Count==0,"staging never writes party or bank");
    var projected=await CobblemonWorldReader.Read(world);await CobblemonOfflineBank.Attach(projected,world,storage);CobblemonEditSession.ProjectWorld(world,projected);
    Check(projected["party"]!.AsArray().Count==0&&CobblemonEditSession.ProjectBank(new JsonArray()).Count==1,"pending action previews both sides");
    CobblemonEditSession.Reset();editSession.Actions.Clear();
    Check(File.ReadAllBytes(initialParty).SequenceEqual(beforeStage)&&!CobblemonEditSession.HasPending,"discard keeps original save intact");
    await CobblemonEditSession.Stage(editSession,pendingMove);
    await CobblemonEditSession.Commit();editSession.Actions.Clear();
    Check((await CobblemonWorldReader.Read(world))["party"]!.AsArray().Count==0&&(await CobblemonOfflineBank.SharedSlots(storage)).Count==1,"explicit commit writes the native move");
    await CobblemonOfflineBank.Transfer(world,storage,player,pokemon,"WITHDRAW",-1,2);
    File.Delete(initialParty);
    var pc=Path.Combine(pcRoot,player+".dat");File.WriteAllBytes(pc,compressed);
    var snapshot=await CobblemonWorldReader.Read(world);
    Check(snapshot["boxes"]!.AsArray()[0]!["slots"]!.AsArray().Count==1,"native PC folder read without mod");
    await CobblemonOfflineMove.Move(world,player,pokemon,0,0,1,29);
    snapshot=await CobblemonWorldReader.Read(world);
    Check(snapshot["boxes"]!.AsArray()[1]!["slots"]!.AsArray()[0]!["index"]!.GetValue<int>()==29,"locked offline filesystem move");
    Check(Directory.EnumerateFiles(pcRoot,"*.bak").Any(),"offline PC backup retained");
    await CobblemonOfflineBank.Transfer(world,storage,player,pokemon,"DEPOSIT",1,29,"42",7);
    snapshot=await CobblemonWorldReader.Read(world);
    await CobblemonOfflineBank.Attach(snapshot,world,storage);
    Check(snapshot["boxes"]!.AsArray()[1]!["slots"]!.AsArray().Count==0&&snapshot["nativeBank"]!.AsArray().Count==1,"deposit removes PC record and adds bank record");
    Check(File.Exists(pc+".old")&&File.ReadAllBytes(pc+".old").SequenceEqual(File.ReadAllBytes(pc)),"native fallback matches committed PC");
    Check(snapshot["nativeBank"]![0]!["payload"]==null,"raw custody payload stays out of frontend");
    var shared=await CobblemonOfflineBank.SharedSlots(storage);
    Check(shared.Count==1&&shared[0]!["sharedBoxId"]!.GetValue<string>()=="42"&&shared[0]!["sharedSlot"]!.GetValue<int>()==7&&shared[0]!["payload"]==null,"native Pokémon occupies actual PKVault box coordinate");
    try{await CobblemonOfflineBank.GuardSharedSlot(storage,"42",7);throw new Exception("reserved slot accepted");}catch(InvalidOperationException){Check(true,"normal Pokémon cannot overwrite a native slot");}
    try{await CobblemonOfflineBank.GuardSharedBox(storage,"42",7);throw new Exception("resize accepted");}catch(InvalidOperationException){Check(true,"box resize cannot orphan native Pokémon");}
    await CobblemonOfflineBank.GuardSharedSlot(storage,"42",8);
    await CobblemonOfflineBank.Transfer(world,storage,player,pokemon,"WITHDRAW",0,0);
    snapshot=await CobblemonWorldReader.Read(world);await CobblemonOfflineBank.Attach(snapshot,world,storage);
    Check(snapshot["nativeBank"]!.AsArray().Count==0&&snapshot["boxes"]!.AsArray()[0]!["slots"]!.AsArray().Count==1,"withdraw moves native record back");
    Check(CobblemonOfflineMove.Decompress(File.ReadAllBytes(pc)).SequenceEqual(original),"bank round trip preserves exact NBT data");
    Check((await CobblemonOfflineBank.SharedSlots(storage)).Count==0,"withdraw releases shared slot");
    // Create a party duplicate and verify that custody refuses it.
    var partyRoot=Path.Combine(world,"pokemon","playerpartystore");Directory.CreateDirectory(partyRoot);
    File.WriteAllBytes(Path.Combine(partyRoot,player+".dat"),compressed);
    try{await CobblemonOfflineBank.Transfer(world,storage,player,pokemon,"DEPOSIT",0,0);throw new Exception("party duplicate accepted");}
    catch(InvalidOperationException){Check(true,"party duplicate rejected");}
    Check(CobblemonOfflineMove.Decompress(File.ReadAllBytes(pc)).SequenceEqual(original),"rejection leaves PC unchanged");
    File.Delete(Path.Combine(partyRoot,player+".dat"));
    File.Delete(Path.Combine(newPartyDir,player+".json"));
    await CobblemonOfflineBank.Transfer(world,storage,player,pokemon,"DEPOSIT",0,0,"42",7);
    var dest=await CobblemonWorldReader.Read(newWorld);
    await CobblemonOfflineBank.Attach(dest,newWorld,storage);
    Check(dest["nativeBank"]!.AsArray().Count==1,"shared custody visible in second world of same player");
    try{await CobblemonOfflineBank.Transfer(newWorld,storage,player,pokemon,"WITHDRAW",0,0);throw new Exception("unregistered destination species accepted");}
    catch(InvalidOperationException){Check(true,"unknown destination species rejected");}
    Check((await CobblemonOfflineBank.SharedSlots(storage)).Count==1,"incompatible destination retains shared custody");
    var destCache=Path.Combine(newWorld,"pkvault");Directory.CreateDirectory(destCache);
    var metadata=new JsonObject{["schema"]=1,["playerId"]=player.ToString("D"),["speciesRegistry"]=new JsonArray(new JsonObject{["id"]="addon:unknown_mon",["implemented"]=true,["forms"]=new JsonArray(new JsonObject{["name"]="custom_form"})})};
    File.WriteAllText(Path.Combine(destCache,"snapshot.json"),CobblemonWorldReader.Serialize(metadata));
    await CobblemonOfflineBank.Transfer(newWorld,storage,player,pokemon,"WITHDRAW",0,0);
    var received=await CobblemonWorldReader.Read(newWorld);
    Check(received["boxes"]![0]!["slots"]![0]!["id"]!.GetValue<string>()==pokemon.ToString("D"),"compatible second world receives original UUID");
    var extractedDestination=CobblemonOfflineMove.ExtractNbt(File.ReadAllBytes(created!),pokemon,0,0);
    Check(extractedDestination.Payload.SequenceEqual(extracted.Payload),"cross-world withdrawal preserves exact native NBT payload");
    Check((await CobblemonOfflineBank.SharedSlots(storage)).Count==0,"cross-world withdrawal releases the original shared slot");
}
finally{if(Directory.Exists(temp))Directory.Delete(temp,true);}
Console.WriteLine($"{checks} native world assertions passed");
