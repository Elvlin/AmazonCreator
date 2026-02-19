namespace KDPVolumeFormatter.Core.Models;

public enum SourceType { TXT, RTF, DOC, DOCX }

public enum ChapterStatus { Clean, NeedsReview }

public enum BlockType { ChapterHeading, Paragraph, SceneBreak, EmptyLine }

public enum VolumeNamingMode { None, VolumeNumber, BookNumber, PartNumber }

public enum SummarySourceMode { Chapters1to4, WholeVolume, CustomRange }

public enum CoverTargetType { EbookFront, PaperbackWrap, HardcoverWrap }

public enum CoverDraftSource { Upload, Generated }

public enum LetteringMode { LocalAuto, AIGeneratedOverlay, UploadOverlay }

public enum ImageScope { Volume, Chapter }

public enum ImagePlacement { ChapterStart, AfterFirstSceneBreak, Custom }

public enum ImageAssetStatus { Draft, Approved, Rejected }

public enum IssueSeverity { Info, Warning, Error }

public enum IssueCategory { Import, ChapterDetection, Formatting, KDPConstraints, Cover, AI, Preflight }

public enum AIProvider { OpenAI, Gemini, Local }

public enum JobType { Import, Clean, Summarize, GenerateCoverArt, GenerateLettering, GenerateInteriorArt, Export }

public enum JobStatus { Pending, Running, Completed, Failed, Canceled }

public enum LineSpacingKind { Single, OnePointFifteen, Double }

public enum TrimSize { SixByNine, FiveFiveByEightFive, FiveByEight, Custom }

public enum ChapterHeadingStyle { Heading1 }

public enum SceneBreakStyle { AsterismsCentered, DiamondOrnament }
